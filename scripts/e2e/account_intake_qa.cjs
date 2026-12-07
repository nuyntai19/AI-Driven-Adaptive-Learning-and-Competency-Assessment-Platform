// Real API checks against the ownership-verified disposable acceptance stack only.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { verify } = require('../../test/cypress/plugins/runtime.cjs');
const { execSql } = require('./fixture_manager.cjs');
const { sqlString } = require('../ops/mysql_admin.cjs');
const { testPassword } = require('./acceptance_stack.cjs');
const base = 'http://127.0.0.1:3002/api/v1';
const results = [];
async function request(token, route, method = 'GET', body) {
  const response = await fetch(base + route, { method, signal: AbortSignal.timeout(30000),
    headers: { 'content-type': 'application/json', ...(token ? { authorization: `Bearer ${token}` } : {}) },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
  const text = await response.text();
  let parsed = null;
  try { parsed = text ? JSON.parse(text) : null; } catch { parsed = { nonJson: true }; }
  return { status: response.status, body: parsed };
}
async function check(name, action) {
  try { await action(); results.push({ name, passed: true }); console.log('PASS ' + name); }
  catch (error) { results.push({ name, passed: false, error: error.message }); console.error('FAIL ' + name + ': ' + error.message); }
}
const count = username => Number(execSql(`SELECT COUNT(*) FROM users WHERE username=${sqlString(username)};`).trim());
async function main() {
  verify();
  const login = await request(null, '/auth/login', 'POST', { centerCode: 'EDUTWIN_A', username: 'manager', password: testPassword });
  assert.equal(login.status, 200);
  const manager = login.body.data.accessToken;
  const username = 'qa.intake.' + Date.now();
  const row = { username, name: "Nguyễn O'Connor / π √ 😀", grade: 10, subject: null, classes: null,
    classIds: [], contact: { email: '', phone: '', dateOfBirth: null } };
  const foreignClass = execSql("SELECT class_id FROM classes WHERE center_id='20000000-0000-0000-0000-000000000002' AND is_deleted=0 LIMIT 1;").trim();
  assert.match(foreignClass, /^[0-9a-f-]{36}$/i, 'A real foreign-center class is required for the boundary test');
  const invalid = [
    ['null body', null], ['missing rows', {}], ['null rows', { rows: null, preview: true }],
    ['empty rows', { rows: [], preview: true }], ['null row', { rows: [null], preview: true }],
    ...[
      ['missing contact', { contact: null }], ['blank username', { username: ' \t\n' }],
      ['blank name', { name: ' \t\n' }], ['long username', { username: 'x'.repeat(101) }],
      ['long name', { name: 'x'.repeat(201) }], ['grade below range', { grade: 9 }],
      ['grade above range', { grade: 13 }], ['missing grade', { grade: null }],
      ['bad email', { contact: { email: 'not-an-email' } }],
      ['bad phone', { contact: { phone: 'abc' } }],
      ['future birthday', { contact: { dateOfBirth: '2099-01-01' } }],
      ['invalid birthday syntax', { contact: { dateOfBirth: 'not-a-date' } }],
      ['foreign class', { classIds: [foreignClass] }],
      ['unknown class', { classIds: ['00000000-0000-4000-8000-000000000001'] }],
      ['duplicate class', { classIds: ['51000000-0000-0000-0000-000000000010', '51000000-0000-0000-0000-000000000010'] }],
    ].map(([name, patch]) => [name, { rows: [{ ...row, ...patch }], preview: true }]),
    ['duplicate usernames in batch', { rows: [row, row], preview: true }],
    ['over 100 rows', { rows: Array(101).fill(row), preview: true }],
  ];
  for (const [name, body] of invalid) await check('intake rejects ' + name, async () => {
    const response = await request(manager, '/center-accounts/students', 'POST', body);
    assert.equal(response.status, 400, `Expected validation rejection, received HTTP ${response.status}`);
    assert.ok(!response.body?.nonJson, 'Validation errors must be structured');
    assert.equal(count(username), 0, 'Validation must not create an account');
  });
  await check('Unicode and punctuation preview creates no account', async () => {
    const response = await request(manager, '/center-accounts/students', 'POST', { rows: [row], preview: true });
    assert.equal(response.status, 200); assert.equal(response.body.count, 1); assert.equal(count(username), 0);
  });
  await check('teacher intake accepts the active subject code and rejects a forged code', async () => {
    const subjects = await request(manager, '/subjects');
    assert.equal(subjects.status, 200);
    const subject = subjects.body.data.find(s => s.subjectId === '30000000-0000-0000-0000-000000000003');
    assert.ok(subject);
    const teacher = { ...row, username: username + '.teacher', grade: null, subject: subject.subjectCode };
    assert.equal((await request(manager, '/center-accounts/teachers', 'POST', { preview: true, rows: [teacher] })).status, 200);
    assert.equal((await request(manager, '/center-accounts/teachers', 'POST', { preview: true, rows: [{ ...teacher, subject: '<script>unknown</script>' }] })).status, 400);
    assert.equal(count(teacher.username), 0);
  });
  await check('selected current class previews and commits a single enrollment', async () => {
    const enrolled = { ...row, username: username + '.enrolled', classIds: ['51000000-0000-0000-0000-000000000010'] };
    assert.equal((await request(manager, '/center-accounts/students', 'POST', { rows: [enrolled], preview: true })).status, 200);
    assert.equal(count(enrolled.username), 0);
    assert.equal((await request(manager, '/center-accounts/students', 'POST', { rows: [enrolled], preview: false })).status, 200);
    assert.equal(count(enrolled.username), 1);
    assert.equal(Number(execSql(`SELECT COUNT(*) FROM class_students sc JOIN users u ON u.user_id=sc.student_id AND u.center_id=sc.center_id WHERE u.username=${sqlString(enrolled.username)};`).trim()), 1);
  });
  let temporaryPassword, initialToken;
  await check('commit generates a temporary password and forces rotation', async () => {
    const created = await request(manager, '/center-accounts/students', 'POST', { rows: [row], preview: false });
    assert.equal(created.status, 200); assert.equal(count(username), 1);
    temporaryPassword = created.body.issued[0].temporaryPassword;
    assert.ok(typeof temporaryPassword === 'string' && temporaryPassword.length >= 12);
    const auth = await request(null, '/auth/login', 'POST', { centerCode: 'EDUTWIN_A', username, password: temporaryPassword });
    assert.equal(auth.status, 200); assert.equal(auth.body.data.user.mustChangePassword, true);
    initialToken = auth.body.data.accessToken;
    const blocked = await request(initialToken, '/students/me/assignments');
    assert.equal(blocked.status, 403); assert.equal(blocked.body.errorCode, 'PASSWORD_CHANGE_REQUIRED');
  });
  await check('password rotation rejects mismatch then revokes the old session and password', async () => {
    assert.ok(initialToken, 'Temporary login must succeed before rotation');
    const newPassword = 'QA-Changed-Only-2026!';
    const route = '/account/me/change-password';
    assert.equal((await request(initialToken, route, 'POST', { currentPassword: temporaryPassword, newPassword, confirmPassword: 'mismatch' })).status, 400);
    assert.equal((await request(initialToken, route, 'POST', { currentPassword: temporaryPassword, newPassword, confirmPassword: newPassword })).status, 200);
    assert.equal((await request(initialToken, '/auth/me')).status, 401);
    assert.equal((await request(null, '/auth/login', 'POST', { centerCode: 'EDUTWIN_A', username, password: temporaryPassword })).status, 401);
    const auth = await request(null, '/auth/login', 'POST', { centerCode: 'EDUTWIN_A', username, password: newPassword });
    assert.equal(auth.status, 200); assert.equal(auth.body.data.user.mustChangePassword, false);
    assert.equal((await request(auth.body.data.accessToken, '/students/me/assignments')).status, 200);
  });
  await check('a later invalid batch row rolls back an earlier valid account', async () => {
    const rollbackName = username + '.rollback';
    const response = await request(manager, '/center-accounts/students', 'POST', { preview: false,
      rows: [{ ...row, username: rollbackName }, { ...row, username: rollbackName + '2', name: ' ' }] });
    assert.equal(response.status, 400); assert.equal(count(rollbackName), 0);
  });
}
main().catch(error => { results.push({ name: 'QA precondition', passed: false, error: error.message }); console.error(error.message); })
  .finally(() => {
    const output = path.resolve('scratch/qa-20261206-all/account-intake-results.json');
    fs.mkdirSync(path.dirname(output), { recursive: true });
    fs.writeFileSync(output, JSON.stringify({ results }, null, 2));
    console.log(JSON.stringify({ passed: results.filter(r => r.passed).length, failed: results.filter(r => !r.passed).length }));
    if (results.some(r => !r.passed)) process.exitCode = 1;
  });
