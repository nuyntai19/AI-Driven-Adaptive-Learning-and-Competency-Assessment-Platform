// Local development, additive only. Preview: node scripts/ops/seed_center_a_english_30.cjs
const assert=require('node:assert/strict');
const {englishBank}=require('./seed_expanded_subject_banks.cjs');
const cases=require('./english_bank_contexts.cjs');
const {readEnv,mysql,sqlString:S}=require('./mysql_admin.cjs');
const topics=['ENG-TENSES','ENG-RELATIVE-CLAUSES','ENG-CONTEXT-VOCAB','ENG10-COMMUNITY','ENG10-READING','ENG11-ENVIRONMENT','ENG11-WRITING','ENG12-CAREERS','ENG12-SPEAKING'];
const norm=t=>t.replace(/^\[DỮ LIỆU DÙNG THỬ[^\]]*\]\s*/u,'').trim().replace(/\s+/g,' ').normalize('NFC').toLowerCase();
function bank(code){
  const pool=englishBank(code,10), rows=[];
  for (let d=1;d<=5;d++) for(let i=0;i<6;i++){
    const grade=Number(code.slice(3,5))||10+i%3;
    let q;
    if(d<=3){
      // Spread excerpts and exercise families rather than taking six adjacent copies.
      const type=i%3+(d-1)*3, person=(i*3+d)%20;
      let idx=code==='ENG-TENSES'?20*type+person:code==='ENG-CONTEXT-VOCAB'?6*((i*5+d)%40)+[[0,1,0],[2,3,4],[5,2,5]][d-1][i%3]:person*12+type;
      if(code==='ENG11-WRITING') idx=person*12+[[5,6,9],[0,1,10],[3,4,8]][d-1][i%3];
      q={...pool[idx]};q.text=q.text.replace(/^\[.*?\] /,'').replace(/\b1 years\b/g,'1 year').replace(/\b1 hours\b/g,'1 hour');
      if(q.solution.startsWith('Đoạn văn nêu trực tiếp:')){
        const para=q.text.split('Question:')[0].split('câu dẫn. ')[1];
        const sentences=para.trim().split(/(?<=\.)\s+(?=[A-Z])/);
        const sourceIndex=code==='ENG12-CAREERS'?[0,0,1,2,2,3,4,4,5]:
          code==='ENG11-ENVIRONMENT'?[0,0,1,1,2,3,3,4,4]:[0,0,0,1,1,2,3,4,5];
        const sentence=sentences[sourceIndex[type]];
        assert.ok(sentence.toLowerCase().includes(q.answer.toLowerCase()),q.text);
        q.solution='Chi tiết làm căn cứ: “'+sentence+'” → Đáp án: '+q.answer+'.';
      }
    } else {
      const row=cases[code]?.[i]??cases.scenario(code,i);
      const j=d===4?1:4;
      q={text:row[0]+'\n'+row[j],answer:row[j+1],solution:row[j+2],focus:code==='ENG-TENSES'?'Phối hợp thì':code==='ENG-RELATIVE-CLAUSES'?'Chức năng của mệnh đề quan hệ':code==='ENG11-WRITING'?'Diễn đạt mục đích và mức độ chắc chắn':code==='ENG12-SPEAKING'?'Trả lời phỏng vấn bằng dẫn chứng':'Suy luận từ ngữ cảnh'};
    }
    assert.ok(q.text&&String(q.answer).trim()&&q.solution&&q.focus); rows.push({...q,grade,difficulty:d});
  }
  assert.equal(new Set(rows.map(r=>norm(r.text))).size,30);return rows;
}
function main(){
 const cfg=readEnv();assert.equal(cfg.ASPNETCORE_ENVIRONMENT||'Development','Development');
 const query=s=>mysql(s,cfg.MYSQL_DATABASE).trim();
 const nodes=query("SELECT n.node_code,n.node_id,n.center_id,n.subject_id,(SELECT q.created_by_teacher_id FROM questions q WHERE q.center_id=n.center_id AND q.primary_topic_node_id=n.node_id AND q.created_by_teacher_id IS NOT NULL AND q.is_deleted=0 ORDER BY q.question_id LIMIT 1) FROM knowledge_nodes n JOIN subjects s ON s.center_id=n.center_id AND s.subject_id=n.subject_id JOIN centers c ON c.center_id=n.center_id WHERE c.center_code='EDUTWIN_A' AND s.subject_code='ENG' AND n.is_active=1 AND n.is_deleted=0 ORDER BY n.node_id").split(/\r?\n/).map(l=>l.split('\t'));
 assert.deepEqual(nodes.map(n=>n[0]).sort(),[...topics].sort());
 const [,,center,subject]=nodes[0];const scope='center_id='+S(center)+' AND subject_id='+S(subject);
 const existing=new Map(query('SELECT question_id,HEX(question_text) FROM questions WHERE '+scope).split(/\r?\n/).map(l=>{const [id,h]=l.split('\t');return [norm(Buffer.from(h,'hex').toString()),id]}));
 const statements=[],ids=[],expected=[];
 for(const [code,node,c,s,author] of nodes){
   assert.equal(c,center);assert.equal(s,subject);assert.match(author,/^[0-9a-f-]{36}$/i);
   for(const [i,q] of bank(code).entries()){
     const id=951000000000+Number(node)*100+i;ids.push(id);
     expected.push([id,node,q.grade,q.difficulty,q.answer,q.solution].join('|'));
     if(existing.has(norm(q.text))){assert.equal(existing.get(norm(q.text)),String(id),'Duplicate prompt: '+q.text);continue;}
     existing.set(norm(q.text),String(id));
     const criteria=JSON.stringify({schemaVersion:'1.0',requiredIdeas:[q.focus],learningFocuses:[q.focus],commonErrors:[],scoringNotes:'Chỉ nhập từ, cụm từ hoặc lựa chọn theo yêu cầu của đề.'});
     statements.push(`INSERT INTO questions(question_id,center_id,subject_id,primary_topic_node_id,created_by_teacher_id,question_type,difficulty,grade_level,question_text,correct_answer,solution,expected_reasoning,grading_criteria,max_score,estimated_time_seconds,reasoning_required,language_code,status,visibility,has_image,created_at,updated_at,is_deleted,row_version,answer_evaluation_mode) VALUES (${id},${S(c)},${S(s)},${Number(node)},${S(author)},'ShortAnswer',${q.difficulty},${q.grade},${S(q.text)},${S(q.answer)},${S(q.solution)},${S(q.solution)},${S(criteria)},10,${45+30*q.difficulty},0,'en','Active','Shared',0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,1,'TextExact');`);
   }
 }
 console.log('Topics:',nodes.length,'Planned:',ids.length,'New:',statements.length);
 if(process.argv.includes('--apply')){
   if(statements.length)query('START TRANSACTION;\n'+statements.join('\n')+'\nCOMMIT;');
   const read=query("SELECT question_id,primary_topic_node_id,grade_level,difficulty,HEX(correct_answer),HEX(solution) FROM questions WHERE "+scope+" AND status='Active' AND visibility='Shared' AND is_deleted=0 AND answer_evaluation_mode='TextExact' AND question_id IN ("+ids.join(',')+")").split(/\r?\n/).map(l=>{const [id,n,g,d,a,s]=l.split('\t');return [id,n,g,d,Buffer.from(a,'hex').toString(),Buffer.from(s,'hex').toString()].join('|')});
   assert.deepEqual(read.sort(),expected.sort());console.log('Verified all',read.length,'rows, answer keys, explanations, grades and difficulty levels.');
 }
}
if(require.main===module)main();
