// Additive, development-only EduTwin A math bank. Preview by default; --apply writes.
const assert=require('node:assert/strict');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
const {mysql,readEnv,sqlString:S}=require('./mysql_admin.cjs');
const {generate,GRADES}=require('./seed_math_practice_bank.cjs');
const R=String.raw;
// Two multi-step families per topic, six variants per family.
function advanced(code,n) {
  const k=n*n;
  switch(code){
  case 'MATH-FUNCTIONS':return [
    ['Hàm hợp',R`Cho $f(x)=2x+${n}$ và $g(f(x))=4x^2$. Tính $g(${3*n})$.`,4*k,R`Giải $f(x)=${3*n}$ được $x=${n}$, nên $g(${3*n})=4\cdot ${n}^2$.`],
    ['Số giao điểm',R`Có bao nhiêu số nguyên $m$ để $y=m$ cắt đồ thị $y=|x^2-${k}|$ tại bốn điểm phân biệt?`,k-1,R`Hai phương trình $x^2=${k}+m$ và $x^2=${k}-m$ phải có hai nghiệm khác nhau và không trùng nhau. Cần $0<m<${k}$.`]];
  case 'MATH10-QUADRATIC':return [
    ['Dấu tam thức',R`Đếm các số nguyên $x$ sao cho $x^2-${4*n}x+${3*k}<0$.`,2*n-1,R`Tam thức bằng $(x-${n})(x-${3*n})$. Hai nghiệm không được lấy; đếm các số nguyên nằm giữa chúng.`],
    ['Tham số và nghiệm',R`Có bao nhiêu số nguyên $m$ để phương trình $x^2-${2*n}x+m=0$ có hai nghiệm dương phân biệt?`,k-1,R`Điều kiện có hai nghiệm phân biệt là $\Delta'=${k}-m>0$. Tổng nghiệm dương nên cần thêm tích nghiệm $m>0$.`]];
  case 'MATH10-COORDINATE':return [
    ['Khoảng cách đến đường thẳng',R`Đường thẳng qua $A(3;4)$, có vectơ pháp tuyến $(3;4)$. Tính khoảng cách từ $P(${3*n};${4*n})$ đến đường thẳng.`,5*(n-1),R`Phương trình đường thẳng là $3x+4y-25=0$. Thay tọa độ $P$ vào công thức khoảng cách được $|${25*n}-25|/5$.`],
    ['Cực trị tọa độ',R`Cho $A(0;${n}), B(${4*n};${n})$. Điểm $M$ di chuyển trên trục hoành. Tìm giá trị nhỏ nhất của $MA^2+MB^2$.`,10*k,R`Đặt $M(t;0)$. Tổng bằng $t^2+(t-${4*n})^2+${2*k}=2(t-${2*n})^2+${10*k}$, nhỏ nhất khi $t=${2*n}$.`]];
  case 'MATH-EXP-LOG':return [
    ['Bất phương trình logarit',R`Có bao nhiêu số nguyên $x$ thỏa $\log_{1/2}(x-${n})\ge -${n}$?`,2**n,R`Hàm logarit nghịch biến. Kết hợp điều kiện xác định được $0<x-${n}\le 2^{${n}}$.`],
    ['Đặt ẩn phụ',R`Phương trình $4^x-${3*2**n}\cdot2^x+${2*4**n}=0$ có hai nghiệm. Tính tổng hai nghiệm.`,2*n+1,R`Đặt $t=2^x>0$. Từ $(t-${2**n})(t-${2**(n+1)})=0$ suy ra $x=${n}$ hoặc $x=${n+1}$.`]];
  case 'MATH11-TRIG':return [
    ['Công thức góc đôi',R`Biết $\tan x=${n}$. Tính $${1+k}\sin(2x)$.`,2*n,R`Thay vào $\sin(2x)=2\tan x/(1+\tan^2 x)$ rồi nhân hai vế với $${1+k}$.`],
    ['Cực trị lượng giác',R`Tìm giá trị lớn nhất của $${3*n}\sin x+${4*n}\cos x-${n}$.`,4*n,R`Biên độ của tổng hai số hạng đầu là $\sqrt{${3*n}^2+${4*n}^2}=${5*n}$. Dấu bằng đạt khi $(\sin x,\cos x)=(3/5,4/5)$. Còn phải trừ $${n}$.`]];
  case 'MATH11-TRIG-EQUATIONS':return [
    ['Điều kiện xác định',R`Đếm nghiệm của $\frac{\sin(2x)}{\cos x}=0$ trên $[0;${2*n}\pi)$.`,2*n,R`Điều kiện $\cos x\ne0$. Rút gọn còn $2\sin x=0$, được $x=k\pi$ với $0\le k<${2*n}$. Các nghiệm đều thỏa điều kiện.`],
    ['Phương trình bậc hai theo sin',R`Đếm nghiệm của $2\sin^2(${n}x)-\sin(${n}x)-1=0$ trên $[0;2\pi)$.`,3*n,R`Đặt $t=\sin(${n}x)$. Từ $(2t+1)(t-1)=0$ có $t=-1/2$ hoặc $t=1$. Mỗi chu kỳ cho ba nghiệm, còn góc $${n}x$ chạy qua $${n}$ chu kỳ.`]];
  case 'MATH-ANTIDERIVATIVE':return [
    ['Diện tích hình phẳng',R`Tính diện tích giữa đồ thị $y=x^2-${6*n}x$ và trục hoành trên đoạn $[0;${6*n}]$.`,36*n**3,R`Đồ thị nằm dưới trục hoành. Diện tích là $\int_0^{${6*n}}(${6*n}x-x^2)\,dx=\frac{${6*n}^3}{6}$.`],
    ['Diện tích giữa hai đồ thị',R`Hai đồ thị $y=x^2$ và $y=${6*n}x$ giới hạn một miền phẳng. Tính diện tích phần của miền này nằm bên phải đường $x=${3*n}$.`,18*n**3,R`Hai giao điểm có hoành độ $0$ và $${6*n}$. Chiều cao $${6*n}x-x^2$ đối xứng qua $x=${3*n}$ nên diện tích cần tìm là $\frac12\int_0^{${6*n}}(${6*n}x-x^2)\,dx$.`]];
  case 'MATH12-DERIVATIVE':return [
    ['Cực trị trên đoạn',R`Tìm giá trị nhỏ nhất của $x^3-${3*k}x$ trên đoạn $[0;${2*n}]$.`,-2*n**3,R`Đạo hàm âm trên $(0;${n})$ và dương trên $(${n};${2*n})$. Thay $x=${n}$ vào hàm số để tính giá trị nhỏ nhất.`],
    ['Tham số và đồng biến',R`Tìm số nguyên lớn nhất $m$ để $f(x)=x^3-${3*n}x^2+3(${2*k}-m)x$ đồng biến trên $\mathbb{R}$.`,k,R`Ta có $f'(x)=3((x-${n})^2+${k}-m)$. Cần $m\le ${k}$; tại dấu bằng đạo hàm chỉ bằng không tại một điểm nên hàm vẫn đồng biến.`]];
  case 'MATH12-OPTIMIZATION':return [
    ['Tối ưu vật liệu',R`Một hộp không nắp có đáy vuông và thể tích $${4*n**3}$ lít. Để dùng ít vật liệu nhất, cạnh đáy bằng bao nhiêu dm?`,2*n,R`Với cạnh đáy $x>0$, diện tích vật liệu $S=x^2+${16*n**3}/x$. Đạo hàm đổi từ âm sang dương khi $2x^3=${16*n**3}$, tức $x=${2*n}$.`],
    ['Cực đại thể tích',R`Trong khối nón cao $${3*n}$ cm, bán kính đáy $${3*n}$ cm, đặt một hình trụ nội tiếp đồng trục, đáy dưới trên đáy nón. Khi thể tích trụ lớn nhất, tính $V/\pi$ theo đơn vị cm³.`,4*n**3,R`Đồng dạng cho bán kính $r=${3*n}-h$. Cực đại hóa $h(${3*n}-h)^2$ trên $[0;${3*n}]$. Đạo hàm $(${3*n}-h)(${3*n}-3h)$ đổi dấu tại $h=${n}$; khi đó $r=${2*n}$.`]];
  }
}
async function main(){
  const deps=path.resolve(__dirname,'../../web/edutwin-web/node_modules');
  const ml=await import(pathToFileURL(path.join(deps,'mathlive/mathlive-ssr.min.mjs')));
  const katex=require(path.join(deps,'katex'));
  const env=readEnv();assert.equal(env.ASPNETCORE_ENVIRONMENT||'Development','Development');
  const db=env.MYSQL_DATABASE;
  const query=q=>mysql(q,db).trim();
  const nodes=query(`SELECT n.node_code,n.node_id,n.center_id,n.subject_id,(SELECT q.created_by_teacher_id FROM questions q WHERE q.center_id=n.center_id AND q.primary_topic_node_id=n.node_id AND q.created_by_teacher_id IS NOT NULL AND q.is_deleted=0 ORDER BY q.question_id LIMIT 1)
    FROM knowledge_nodes n JOIN centers c ON c.center_id=n.center_id JOIN subjects s ON s.center_id=n.center_id AND s.subject_id=n.subject_id
    WHERE c.center_code='EDUTWIN_A' AND s.subject_code='MATH' AND n.is_active=1 AND n.is_deleted=0 ORDER BY n.node_id`).split(/\r?\n/).map(l=>l.split('\t'));
  assert.deepEqual(nodes.map(row=>row[0]).sort(),Object.keys(GRADES).sort());
  const statements=[],ids=[];let formulas=0;
  for(const [code,node,center,subject,author] of nodes){
    assert.match(author,/^[0-9a-f-]{36}$/i);
    const source=generate(code),bank=[];
    for(let d=1;d<=3;d++)for(let j=0;j<6;j++){
      const q=source[(2*(d-1)+j%2)*12+2+Math.floor(j/2)];
      bank.push({...q,text:q.text.replace(/^\[.*?\] /,'').replace(' Chỉ nhập giá trị được hỏi ở dòng đáp án cuối.',''),difficulty:d});
    }
    for(let d=4;d<=5;d++)for(let n=2;n<=7;n++){
      const [focus,text,answer,solution]=advanced(code,n)[d-4];bank.push({focus,text,answer:String(answer),solution,difficulty:d});
    }
    assert.equal(new Set(bank.map(q=>q.text)).size,30);
    const existing=query(`SELECT question_id,HEX(question_text) FROM questions WHERE center_id=${S(center)} AND subject_id=${S(subject)} AND is_deleted=0`);
    const byText=new Map(existing.split(/\r?\n/).map(l=>{const [id,hex]=l.split('\t');return [Buffer.from(hex,'hex').toString(),id]}));
    let count=0;
    bank.forEach((q,i)=>{
      const id=950000000000+Number(node)*100+i;ids.push(id);
      assert.match(q.answer,/^-?\d+(\/\d+)?$/);
      const fraction=q.answer.split('/');
      const display=fraction.length===2?R`\frac{${fraction[0]}}{${fraction[1]}}`:q.answer;
      const solution=q.solution+' Đáp số: $'+display+'$.';
      const fields=[q.text,solution];
      for(const field of fields){const parts=field.split('$');assert.ok(parts.length%2===1);
        for(let p=1;p<parts.length;p+=2){assert.deepEqual(ml.validateLatex(parts[p]),[],parts[p]);katex.renderToString(parts[p],{throwOnError:true});formulas++;}}
      if(byText.has(q.text)){assert.equal(byText.get(q.text),String(id),'Existing question text collision');return;}
      const crit=JSON.stringify({schemaVersion:'1.0',requiredIdeas:[q.focus],learningFocuses:[q.focus],commonErrors:[],scoringNotes:'Chấp nhận giá trị số hoặc phân số tương đương.'});
      statements.push(`INSERT INTO questions(question_id,center_id,subject_id,primary_topic_node_id,created_by_teacher_id,question_type,difficulty,grade_level,question_text,correct_answer,solution,expected_reasoning,grading_criteria,max_score,estimated_time_seconds,reasoning_required,language_code,status,visibility,has_image,created_at,updated_at,is_deleted,row_version,answer_evaluation_mode) VALUES (${id},${S(center)},${S(subject)},${Number(node)},${S(author)},'ShortAnswer',${q.difficulty},${GRADES[code]},${S(q.text)},${S(q.answer)},${S(solution)},${S(solution)},${S(crit)},10,${60*q.difficulty},0,'vi','Active','Shared',0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,1,'NumericRational');`);count++;
    });console.log(code, count);
  }
  console.log('MathLive/KaTeX formulas validated:',formulas,'New questions:',statements.length);
  if(process.argv.includes('--apply')){
    if(statements.length)query('START TRANSACTION;\n'+statements.join('\n')+'\nCOMMIT;');
    const groups=query(`SELECT primary_topic_node_id,grade_level,difficulty,COUNT(*) FROM questions WHERE question_id IN (${ids.join(',')}) AND status='Active' AND visibility='Shared' AND is_deleted=0 AND answer_evaluation_mode='NumericRational' GROUP BY primary_topic_node_id,grade_level,difficulty`).split(/\r?\n/);
    assert.equal(groups.length,45);assert.ok(groups.every(l=>l.endsWith('\t6')));console.log('Verified 45 topic/difficulty groups of six in DB');
  }
}
main().catch(err=>{console.error(err);process.exitCode=1;});
