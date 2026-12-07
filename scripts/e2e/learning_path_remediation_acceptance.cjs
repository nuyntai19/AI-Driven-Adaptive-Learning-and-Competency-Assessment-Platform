// Real HTTP/MySQL check; fixtures are restricted to the owned disposable acceptance schema.
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { manifest, testPassword } = require('./acceptance_stack.cjs');
const { execSql, CENTER_A_ID } = require('./fixture_manager.cjs');
const { sqlString } = require('../ops/mysql_admin.cjs');
const base = 'http://127.0.0.1:3002/api/v1';
const report = { generatedAt: new Date().toISOString(), kind: 'docker-http-mysql', steps: [] };
let token;
async function api(route, method = 'GET', body) {
  const response = await fetch(base + route, { method,
    headers: { 'content-type': 'application/json', ...(token ? { authorization: `Bearer ${token}` } : {}) },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }), signal: AbortSignal.timeout(30000) });
  const raw = await response.text();
  const data = raw ? JSON.parse(raw) : null;
  assert.equal(response.status, 200, `${method} ${route}: ${response.status} ${data?.detail ?? data?.title ?? ''}`);
  return data;
}
async function main() {
  const state = manifest();
  report.database = state.database;
  token = (await api('/auth/login', 'POST', { centerCode: 'EDUTWIN_A', username: 'student02', password: testPassword })).data.accessToken;
  const english = (await api('/subjects?isActive=true')).data.find(s => /Anh|English/i.test(s.subjectName));
  assert.ok(english);
  const subjectId = english.subjectId;
  const context = (await api(`/students/me/academic-context?subjectId=${subjectId}`)).data;
  const classId = context.selectedClassId;
  assert.ok(classId);
  const scope = `subjectId=${subjectId}&classId=${classId}`;
  const map = await api(`/students/me/learning-paths/capability-map?${scope}`);
  const skill = map.skills.find(s => s.skillName === 'Thì' && s.availability !== 'PrerequisiteBlocked')
    ?? map.skills.find(s => s.availability !== 'PrerequisiteBlocked');
  assert.ok(skill);
  assert.match(skill.skillId, /^\d+$/);
  report.skill = { id: skill.skillId, name: skill.skillName };
  // Replace only this skill's question bank in the disposable schema. No grades or evidence are inserted.
  let sql = `CREATE TEMPORARY TABLE repair_template LIKE questions;
    INSERT INTO repair_template SELECT * FROM questions WHERE center_id=${sqlString(CENTER_A_ID)} AND subject_id=${sqlString(subjectId)} AND primary_topic_node_id=${skill.skillId} AND is_deleted=0 LIMIT 1;
    UPDATE questions SET status='Draft' WHERE center_id=${sqlString(CENTER_A_ID)} AND primary_topic_node_id=${skill.skillId};`;
  for (let i = 0; i < 40; i++) {
    const id = crypto.randomBytes(5).readUIntBE(0, 5);
    sql += `UPDATE repair_template SET question_id=${id},question_type='ShortAnswer',answer_evaluation_mode='TextExact',
      question_text=${sqlString(`Isolated 70% repair test ${i + 1}: enter fixture`)},correct_answer='fixture',
      solution='Test answer: fixture',expected_reasoning='Hiện tại tiếp diễn',
      grading_criteria=JSON_OBJECT('learningFocuses',JSON_ARRAY('Hiện tại tiếp diễn')),difficulty=1,
      reasoning_required=0,has_image=0,status='Active',is_deleted=0,max_score=10,created_at=UTC_TIMESTAMP(6),updated_at=UTC_TIMESTAMP(6),row_version=1;
      INSERT INTO questions SELECT * FROM repair_template;`;
  }
  execSql(sql + 'DROP TEMPORARY TABLE repair_template;');
  const goal = await api('/students/me/learning-goals', 'POST', { subjectId, classId, goalType: 'Foundation',
    title: 'Isolated repair threshold 70% regression', targetSkillIds: [skill.skillId],
    availableMinutesPerDay: 60, availableDaysPerWeek: 5,
    deadlineDate: new Date(Date.now() + 30 * 86400000).toISOString(), schedule: { questionReuseDelayDays: 0 } });
  const proposal = await api('/students/me/path-proposals', 'POST', { goalId: goal.goalId, subjectId, classId });
  assert.equal(proposal.isPlacement, false);
  const accepted = await api(`/students/me/path-proposals/${proposal.proposalId}/accept`, 'POST');
  report.learningPathId = accepted.learningPathId;
  const original = proposal.milestones.flatMap(m => m.missions).find(m => m.purpose === 'Practice' && m.skillId === skill.skillId);
  assert.ok(original, 'proposal must have a practice mission');
  async function finish(missionId, correct, label) {
    const run = await api(`/students/me/missions/${missionId}/start?questionCount=5`, 'POST');
    assert.equal(run.activities.length, 5);
    for (const [index, activity] of run.activities.entries()) {
      const q = activity.question.question;
      await api(`/students/me/activity-runs/${activity.activityRunId}/submissions`, 'POST', {
        clientSubmissionId: crypto.randomUUID(), questionId: String(q.questionId),
        finalAnswer: index < correct ? 'fixture' : '__wrong_repair_test__', timeSpentSeconds: 30 });
    }
    let result;
    const deadline = Date.now() + 90000;
    do {
      result = await api(`/students/me/mission-runs/${run.sessionRunId}/evaluate-v4?confirmSubmission=true`, 'POST');
      if (result.outcome !== 'PendingGrading') break;
      await new Promise(resolve => setTimeout(resolve, 1000));
    } while (Date.now() < deadline);
    assert.equal(result.outcome, 'ActivityOnlyCompleted');
    assert.equal(result.practiceAccuracy, correct / 5);
    assert.match(result.nextStep, /70%/);
    const persisted = execSql(`SELECT COUNT(*),SUM(a.is_correct=1) FROM issued_items i JOIN activity_runs ar ON ar.activity_run_id=i.activity_run_id JOIN attempts a ON a.attempt_id=i.attempt_id WHERE ar.session_run_id=${run.sessionRunId};`).trim().split('\t').map(Number);
    assert.deepEqual(persisted, [5, correct]);
    report.steps.push({ label, missionId, runId: run.sessionRunId, correct, total: 5,
      accuracy: result.practiceAccuracy, nextStep: result.nextStep });
    console.log(`PASS ${label}: ${correct}/5; ${result.nextStep}`);
    return result;
  }
  async function plan() {
    return JSON.parse(execSql(`SELECT plan_json FROM learning_paths WHERE learning_path_id=${sqlString(accepted.learningPathId)};`).trim());
  }
  const failed = await finish(original.missionId, 0, 'Main all wrong');
  assert.match(failed.nextStep, /0\/2/);
  for (const [round, correct] of [[1, 4], [2, 3], [3, 4]]) {
    const current = await plan();
    const branch = current.milestones.flatMap(m => m.missions).find(m => m.purpose === 'Practice' && m.remediationRound === round);
    assert.ok(branch, `repair round ${round} must exist`);
    const result = await finish(branch.missionId, correct, `Repair round ${round}`);
    const updated = await plan();
    const milestone = updated.milestones.find(m => m.missions.some(item => item.missionId === branch.missionId));
    assert.equal(milestone.readyForCheck, false);
    if (round < 3) {
      assert.match(result.nextStep, /1\/2/);
      assert.ok(milestone.missions.some(m => m.purpose === 'Practice' && m.remediationRound === round + 1));
      const check = milestone.missions.find(m => m.purpose === 'IndependentCheck' && !m.isProbe);
      if (check) {
        const blocked = await fetch(base + `/students/me/missions/${check.missionId}/start`, {
          method: 'POST', headers: { authorization: `Bearer ${token}`, 'content-type': 'application/json' }, body: '{}' });
        assert.equal(blocked.status, 422, 'independent check must remain blocked');
        assert.match((await blocked.json()).detail, /Nhánh ôn phần yếu|hoàn thành phần học và luyện/i);
      }
    } else {
      assert.match(result.nextStep, /Đã có 2 bộ ôn/);
      assert.match(result.nextStep, /Quay lại bộ luyện tổng hợp/);
      assert.ok(!milestone.missions.some(m => m.remediationRound === 4));
      const next = milestone.missions.filter(m => m.purpose === 'Practice' && !m.remediationRound && m.missionId !== original.missionId).at(-1);
      assert.ok(next);
      const agenda = await api(`/students/me/learning-agenda?${scope}&availableMinutes=60`);
      assert.equal(agenda.missions.find(m => m.missionId === branch.missionId)?.remediationStatus, 'ReturnedToMain');
      const mainRun = await api(`/students/me/missions/${next.missionId}/start?questionCount=5`, 'POST');
      assert.equal(mainRun.activities.length, 5);
      report.mainPracticeUnlocked = true;
    }
  }
  report.passed = true;
}
main().catch(error => { report.passed = false; report.error = error.message; console.error(error.message); process.exitCode = 1; })
  .finally(() => { fs.mkdirSync(path.join(__dirname, '../../scratch'), { recursive: true });
    fs.writeFileSync(path.join(__dirname, '../../scratch/repair-70-docker-results.json'), JSON.stringify(report, null, 2)); });
