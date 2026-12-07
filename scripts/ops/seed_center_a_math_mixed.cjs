// Development only. Preview by default; --apply inserts missing rows in a transaction.
const assert = require('node:assert/strict');
const { mysql, readEnv, sqlString: s } = require('./mysql_admin.cjs');
const { generate, GRADES } = require('./seed_math_practice_bank.cjs');
const env = readEnv();
assert.equal(env.ASPNETCORE_ENVIRONMENT || 'Development', 'Development');
const query = sql => mysql(sql, env.MYSQL_DATABASE).trim();
const nodes = query("SELECT n.node_code,n.node_id,n.center_id,n.subject_id,(SELECT q.created_by_teacher_id FROM questions q WHERE q.center_id=n.center_id AND q.primary_topic_node_id=n.node_id AND q.created_by_teacher_id IS NOT NULL AND q.is_deleted=0 ORDER BY q.question_id LIMIT 1) FROM knowledge_nodes n JOIN centers c ON c.center_id=n.center_id JOIN subjects t ON t.subject_id=n.subject_id AND t.center_id=n.center_id WHERE c.center_code='EDUTWIN_A' AND t.subject_code='MATH' AND n.is_active=1 AND n.is_deleted=0").split(/\r?\n/).map(l=>l.split('\t'));
const sql=[], ids=[];
for (const [index,code] of Object.keys(GRADES).entries()) {
  const matches=nodes.filter(n=>n[0]===code); assert.equal(matches.length,1,code);
  const [,node,center,subject,author]=matches[0]; assert.match(author,/^[\da-f-]{36}$/i);
  const pool=generate(code);
  for(let f=0;f<10;f++) {
    const essay=f%2===1, id=951000000000+index*100+f;
    const q=pool[f*12+8+(f%4)];
    const stem=q.text.replace(/^\[.*?\] /,'').replace(' Chỉ nhập giá trị được hỏi ở dòng đáp án cuối.','');
    const text=stem+(essay?' Trình bày cách giải và giải thích kết luận.':' Chọn đáp án đúng.');
    const type=essay?'Essay':'MultipleChoice';
    const [num,den=1]=q.answer.split('/').map(Number);
    const slot=(index+Math.floor(f/2))%4, label='ABCD'[slot];
    ids.push(id);
    const existing=query('SELECT HEX(question_text),question_type,center_id,subject_id FROM questions WHERE question_id='+id);
    if(existing){const [hex,t,c,sub]=existing.split('\t');assert.equal(Buffer.from(hex,'hex').toString(),text);assert.deepEqual([t,c,sub],[type,center,subject]);continue;}
    const criteria={schemaVersion:'1.0',requiredIdeas:[q.focus],learningFocuses:[q.focus],commonErrors:[],scoringNotes:essay?'Chấp nhận cách giải tương đương.':'Chọn đúng một phương án.',criteria:essay?[
      {criterionId:'method',title:'Chọn phương pháp',description:'Thiết lập đúng công thức hoặc quan hệ cho bài toán: '+q.focus,maxScore:3},
      {criterionId:'work',title:'Triển khai lập luận',description:q.solution,maxScore:5},
      {criterionId:'result',title:'Kết luận',description:'Kết quả tương đương '+q.answer,maxScore:2}]:[]};
    sql.push('INSERT INTO questions(question_id,center_id,subject_id,primary_topic_node_id,created_by_teacher_id,question_type,difficulty,grade_level,question_text,correct_answer,solution,expected_reasoning,grading_criteria,max_score,estimated_time_seconds,reasoning_required,language_code,status,visibility,has_image,created_at,updated_at,is_deleted,row_version,answer_evaluation_mode) VALUES ('+
      [id,s(center),s(subject),Number(node),s(author),s(type),q.difficulty,GRADES[code],s(text),s(essay?q.answer:label),s(q.solution+' Đáp số: $'+q.answer+'$.'),s(q.solution),s(JSON.stringify(criteria)),10,essay?q.seconds*2:q.seconds,essay?1:0,s('vi'),s('Active'),s('Shared'),0,'UTC_TIMESTAMP(6)','UTC_TIMESTAMP(6)',0,1,s(essay?'Manual':'TextExact')].join(',')+');');
    sql.push('INSERT INTO question_knowledge_nodes(center_id,question_id,node_id,mapping_role,created_at) VALUES ('+[s(center),id,Number(node),s('Primary'),'UTC_TIMESTAMP(6)'].join(',')+');');
    if(!essay)for(let k=0;k<4;k++){
      const numerator=num+(k-slot)*den;
      const value=den===1?String(numerator):'\\frac{'+numerator+'}{'+den+'}';
      sql.push('INSERT INTO question_options(option_id,center_id,question_id,option_label,option_text,is_correct,order_index,created_at,updated_at) VALUES ('+
        [id*1000+k+1,s(center),id,s('ABCD'[k]),s('$'+value+'$'),Number(k===slot),k+1,'UTC_TIMESTAMP(6)','UTC_TIMESTAMP(6)'].join(',')+');');
    }
  }
}
console.log('New questions:',sql.filter(v=>v.startsWith('INSERT INTO questions(')).length);
if(process.argv.includes('--apply')){
  if(sql.length)query('START TRANSACTION;\n'+sql.join('\n')+'\nCOMMIT;');
  const groups=query('SELECT grade_level,question_type,COUNT(*) FROM questions WHERE question_id IN ('+ids.join(',')+") AND is_deleted=0 AND status='Active' GROUP BY grade_level,question_type ORDER BY grade_level,question_type");
  assert.equal(groups.split('\n').length,6); assert.ok(groups.split(/\r?\n/).every(l=>l.endsWith('\t15'))); console.log(groups);
  assert.equal(query('SELECT COUNT(*) FROM (SELECT question_id FROM question_options WHERE question_id IN ('+ids.join(',')+') AND is_deleted=0 GROUP BY question_id HAVING COUNT(*)=4 AND SUM(is_correct)=1) o'),'45');
}
