// Explicit local-development demo content, additive and repeatable.
// English writing/speaking topics receive closed, auto-gradable scaffolding tasks;
// authored essays and speaking assessments are preserved.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const {mysql, readEnv, sqlString} = require('./mysql_admin.cjs');
const math = require('./seed_math_practice_bank.cjs');
const PREFIX = '[DỮ LIỆU DÙNG THỬ · MỞ RỘNG V2]';
const NAMES = ['Lan','Minh','Hoa','Nam','Mai','An','Linh','Binh','Trang','Huy','Nga','Long','Phuong','Khanh','Thao','Duc','Nhi','Son','Yen','Bao'];
const PLACES = ['Green Park','River Hall','Maple School','East Library','Hill Centre','North Garden','Lake School','West Hall','Sunrise Park','Oak Library','Pine Centre','Elm School','South Garden','Rose Hall','Forest Park','Blue Library','Cedar School','Spring Centre','Lotus Hall','Valley Park'];
// base, third person singular, past, participle, -ing, object
const VERBS = [
 ['play','plays','played','played','playing','chess'], ['read','reads','read','read','reading','a book'],
 ['write','writes','wrote','written','writing','a report'], ['study','studies','studied','studied','studying','English'],
 ['clean','cleans','cleaned','cleaned','cleaning','the classroom'], ['cook','cooks','cooked','cooked','cooking','dinner'],
 ['paint','paints','painted','painted','painting','a picture'], ['build','builds','built','built','building','a model'],
 ['prepare','prepares','prepared','prepared','preparing','a presentation'], ['practise','practises','practised','practised','practising','the piano'],
 ['repair','repairs','repaired','repaired','repairing','a bicycle'], ['watch','watches','watched','watched','watching','a film'],
 ['design','designs','designed','designed','designing','a poster'], ['organise','organises','organised','organised','organising','a workshop'],
 ['collect','collects','collected','collected','collecting','plastic bottles'], ['plant','plants','planted','planted','planting','trees'],
 ['wash','washes','washed','washed','washing','the dishes'], ['draw','draws','drew','drawn','drawing','a map'],
 ['make','makes','made','made','making','a cake'], ['record','records','recorded','recorded','recording','a podcast'],
];
const TENSES = [
 ['Hiện tại đơn',v=>v[1],(n,v)=>`${n} ___ ${v[5]} every Saturday. (${v[0]})`,'Chủ ngữ tên riêng số ít, thói quen: dùng động từ ngôi thứ ba số ít.'],
 ['Hiện tại tiếp diễn',v=>v[4],(n,v)=>`Look! ${n} is ___ ${v[5]} now. (${v[0]})`,'Sau is trong hiện tại tiếp diễn dùng V-ing.'],
 ['Quá khứ đơn',v=>v[2],(n,v)=>`${n} ___ ${v[5]} yesterday. (${v[0]})`,'Yesterday chỉ thời điểm quá khứ đã kết thúc; dùng dạng quá khứ.'],
 ['Quá khứ tiếp diễn',v=>v[4],(n,v)=>`At 8 p.m. yesterday, ${n} was ___ ${v[5]}. (${v[0]})`,'Sau was dùng V-ing để diễn tả hoạt động đang xảy ra tại một thời điểm quá khứ.'],
 ['Hiện tại hoàn thành',v=>v[3],(n,v)=>`${n} has already ___ ${v[5]}. (${v[0]})`,'Sau has trong hiện tại hoàn thành dùng quá khứ phân từ.'],
 ['Quá khứ hoàn thành',v=>v[3],(n,v)=>`Before the visitors arrived, ${n} had ___ ${v[5]}. (${v[0]})`,'Hành động xảy ra trước một mốc quá khứ: had + quá khứ phân từ.'],
 ['Tương lai đơn',v=>v[0],(n,v)=>`${n} will ___ ${v[5]} tomorrow. (${v[0]})`,'Sau will dùng động từ nguyên mẫu.'],
 ['Tương lai tiếp diễn',v=>v[4],(n,v)=>`At this time tomorrow, ${n} will be ___ ${v[5]}. (${v[0]})`,'Tương lai tiếp diễn: will be + V-ing.'],
 ['Tương lai hoàn thành',v=>v[3],(n,v)=>`By 8 p.m. tomorrow, ${n} will have ___ ${v[5]}. (${v[0]})`,'Hoàn tất trước một mốc tương lai: will have + quá khứ phân từ.'],
 ['Hiện tại hoàn thành tiếp diễn',v=>v[4],(n,v)=>`${n} has been ___ ${v[5]} for two hours and is still doing it. (${v[0]})`,'Quá trình kéo dài đến hiện tại: has been + V-ing.'],
 ['Quá khứ hoàn thành tiếp diễn',v=>v[4],(n,v)=>`When I arrived, ${n} had been ___ ${v[5]} for an hour. (${v[0]})`,'Quá trình kéo dài trước một mốc quá khứ: had been + V-ing.'],
 ['Tương lai hoàn thành tiếp diễn',v=>v[4],(n,v)=>`By noon tomorrow, ${n} will have been ___ ${v[5]} for two hours. (${v[0]})`,'Quá trình kéo dài đến một mốc tương lai: will have been + V-ing.'],
];
const VOCAB = [
 ['volunteer','người tình nguyện','noun','A person who works for a charity without pay is a ___.'],
 ['environment','môi trường','noun','We should protect the natural ___ around us.'],
 ['recycle','tái chế','verb','Please ___ these used bottles into new materials.'],
 ['interview','cuộc phỏng vấn','noun','The employer invited me to a job ___.'],
 ['employer','người sử dụng lao động','noun','A person or company that hires workers is an ___.'],
 ['employee','nhân viên','noun','A person who works for a company is an ___.'],
 ['reliable','đáng tin cậy','adjective','You can trust Mai to finish on time because she is ___.'],
 ['confident','tự tin','adjective','She believes in her own ability and feels ___ before the presentation.'],
 ['teamwork','sự làm việc nhóm','noun','Cooperating well with other team members is good ___.'],
 ['deadline','hạn chót','noun','Friday is the final date for submitting the report: it is the ___.'],
 ['conserve','bảo tồn','verb','We must ___ natural resources for future generations.'],
 ['pollution','sự ô nhiễm','noun','Smoke and harmful waste can cause air and water ___.'],
 ['renewable','có thể tái tạo','adjective','Solar energy is ___ because sunlight is naturally replenished.'],
 ['experience','kinh nghiệm','noun','Skills gained through doing a job are work ___.'],
 ['qualification','bằng cấp hoặc chứng chỉ chuyên môn','noun','A recognised certificate for a job is a professional ___.'],
 ['communicate','giao tiếp','verb','We use words and gestures to ___ with other people.'],
 ['collaborate','hợp tác','verb','The two teams will ___ on the same project.'],
 ['sustainable','bền vững','adjective','Development that meets present needs without harming future generations is ___.'],
 ['initiative','sáng kiến hoặc sự chủ động','noun','She showed ___ by solving the problem before anyone asked.'],
 ['community','cộng đồng','noun','People who live in the same area form a local ___.'],
 ['donate','quyên góp','verb','We will ___ money to help the local hospital.'],
 ['charity','tổ chức từ thiện','noun','An organisation that helps people in need is a ___.'],
 ['habitat','môi trường sống tự nhiên','noun','The forest is the natural ___ of these birds.'],
 ['biodiversity','sự đa dạng sinh học','noun','The variety of living species in an area is its ___.'],
 ['emission','sự phát thải','noun','The release of gas into the atmosphere is an ___.'],
 ['efficient','hiệu quả và ít lãng phí','adjective','This machine does the same work using less energy, so it is more ___.'],
 ['reduce','giảm','verb','We should ___ the amount of waste we produce.'],
 ['reuse','tái sử dụng','verb','Instead of throwing the bag away, we can ___ it for shopping.'],
 ['compost','phân ủ hữu cơ','noun','Decomposed food scraps used to enrich soil are called ___.'],
 ['drought','hạn hán','noun','A long period with little or no rain is a ___.'],
 ['flood','lũ lụt','noun','When water covers land that is normally dry, there is a ___.'],
 ['adapt','thích nghi','verb','Animals may need to ___ to a changing climate.'],
 ['application','đơn ứng tuyển','noun','The completed form sent to request a job is a job ___.'],
 ['salary','tiền lương định kỳ','noun','A fixed regular payment for work is a ___.'],
 ['promotion','sự thăng chức','noun','Moving to a higher position at work is a ___.'],
 ['reference','người hoặc thư giới thiệu trong tuyển dụng','noun','A former manager who can describe your work may provide a job ___.'],
 ['flexible','linh hoạt','adjective','Working hours that can change to suit different needs are ___.'],
 ['responsibility','trách nhiệm','noun','Taking care of this task is my ___.'],
 ['creative','sáng tạo','adjective','Someone who develops original ideas is ___.'],
 ['patient','kiên nhẫn','adjective','Someone who stays calm while waiting is ___.'],
];

function englishBank(code, grade) {
  const questions=[];
  const add=(text,answer,solution,focus,difficulty=2)=>questions.push({text:`${PREFIX} ${text}`,answer:String(answer),solution,focus,difficulty,seconds:60+(difficulty-1)*30,mode:'TextExact',grade});
  if(code==='ENG-TENSES') {
    for(const [i,tense] of TENSES.entries()) for(const [j,v] of VERBS.entries()) {
      const [focus,answer,prompt,rule]=tense;
      add(`Điền đúng dạng của động từ trong ngoặc; chỉ nhập phần còn thiếu. ${prompt(NAMES[j],v)}`,answer(v),`${rule} Đáp án: ${answer(v)}.`,focus,Math.min(5,1+Math.floor(i/3)));
    }
  } else if(code==='ENG-RELATIVE-CLAUSES') {
    for(let j=0;j<20;j++) {
      const n=NAMES[j],p=PLACES[j];
      const items=[
        [`The student ___ leads the project at ${p} is ${n}. (who / which)`,'who','Who làm chủ ngữ chỉ người.','Đại từ quan hệ who'],
        [`The person to ___ I spoke at ${p} was ${n}. (whom / whose)`,'whom','Sau giới từ to, dùng whom làm tân ngữ chỉ người.','Đại từ quan hệ whom'],
        [`${n} is the student ___ project won the prize at ${p}. (whose / who)`,'whose','Whose diễn tả sở hữu, đứng trước project.','Đại từ quan hệ whose'],
        [`The book ___ ${n} borrowed from ${p} is interesting. (which / who)`,'which','Which thay thế danh từ book chỉ vật, làm tân ngữ.','Đại từ quan hệ which'],
        [`${p} is the place ___ ${n} studies after school. (where / when)`,'where','Where thay cho trạng ngữ nơi chốn.','Trạng từ quan hệ where'],
        [`${n} remembers the day ___ the project at ${p} began. (when / where)`,'when','When bổ nghĩa cho day chỉ thời gian.','Trạng từ quan hệ when'],
        [`Everything ___ ${n} said about ${p} was true. (that / who)`,'that','Everything là đại từ bất định; chọn that trong hai lựa chọn.','Đại từ quan hệ that'],
        [`${n}, ___ teaches at ${p}, is helping us. (who / that)`,'who','Mệnh đề không xác định về người dùng who, không dùng that.','Mệnh đề quan hệ không xác định'],
        [`The laptop, ___ ${n} uses at ${p}, is new. (which / that)`,'which','Mệnh đề không xác định về vật dùng which, không dùng that.','Mệnh đề quan hệ không xác định'],
        [`The room in ___ ${n} works at ${p} is quiet. (which / where)`,'which','Sau giới từ in dùng which; in where không phù hợp.','Giới từ và đại từ quan hệ'],
        [`The colleague with ___ ${n} works at ${p} is friendly. (whom / whose)`,'whom','Whom làm tân ngữ sau giới từ with.','Giới từ và đại từ quan hệ'],
        [`The organisation ___ website ${n} designed is based at ${p}. (whose / where)`,'whose','Website thuộc về organisation; dùng whose.','Quan hệ sở hữu'],
      ];
      items.forEach(([text,answer,solution,focus],i)=>add(`Chọn một từ trong ngoặc, chỉ nhập từ đó. ${text}`,answer,solution,focus,Math.min(5,1+Math.floor(i/3))));
    }
  } else if(code==='ENG-CONTEXT-VOCAB') {
    for(let j=0;j<VOCAB.length;j++) {
      const [word,meaning,pos,sentence]=VOCAB[j],other=VOCAB[(j+7)%VOCAB.length];
      const focus='Từ vựng theo ngữ cảnh';
      add(`Chọn từ có nghĩa “${meaning}”: ${word} / ${other[0]}. Chỉ nhập từ tiếng Anh.`,word,`${word}: ${meaning}.`,focus,1);
      add(`Từ “${word}” có nghĩa nào? A. ${j%2?other[1]:meaning}; B. ${j%2?meaning:other[1]}. Chỉ nhập A hoặc B.`,j%2?'B':'A',`Nghĩa đúng: ${meaning}.`,focus,1);
      add(`Điền từ phù hợp từ hai lựa chọn ${word} / ${other[0]}. ${sentence}`,word,`Dựa vào ngữ cảnh: ${word} nghĩa là ${meaning}.`,focus,2);
      add(`Trong câu hoàn chỉnh “${sentence.replace('___',word)}”, từ ${word} thuộc loại nào? Chỉ nhập noun, verb hoặc adjective.`,pos,`Trong câu này, ${word} là ${pos}.`,'Từ loại',2);
      add(`Hoàn thành chính tả từ nghĩa là “${meaning}”: ${word.slice(0,-1)}_. Chỉ nhập toàn bộ từ.`,word,`Từ hoàn chỉnh là ${word}.`,'Chính tả từ vựng',2);
      add(`Đọc câu: “${sentence.replace('___',word)}” Chép đúng từ mang nghĩa “${meaning}” trong câu.`,word,`Từ cần tìm là ${word}, nghĩa là ${meaning}.`,focus,3);
    }
  } else if(['ENG10-COMMUNITY','ENG10-READING','ENG11-ENVIRONMENT','ENG12-CAREERS'].includes(code)) {
    for(let j=0;j<20;j++) {
      const n=NAMES[j],place=PLACES[j],day=['Monday','Tuesday','Wednesday','Thursday','Friday'][j%5];
      let passage,fields;
      if(code==='ENG12-CAREERS') {
        const role=['designer','accountant','technician','assistant','developer'][j%5];
        const company=`${['Maple','Oak','River','Green','Lotus'][j%5]} Studio ${j+1}`;
        const hours=20+j,years=1+j%5;
        passage=`${n} is applying for a ${role} position at ${company}. The office is next to ${place}. The job requires ${hours} hours per week and ${years} years of experience. Applications close on ${day}. Candidates must send a CV by email. The manager is Ms Taylor. Interviews are online and last ${20+j} minutes. The company offers training and values teamwork.`;
        fields=[['Which position is advertised?',role],['Which company is hiring?',company],['Which place is next to the office?',place],['How many hours per week does the job require? Write digits.',hours],['How many years of experience are required? Write digits.',years],['On which day do applications close?',day],['Which document must candidates send?','CV'],['How must candidates send applications?','email'],['Who is the manager?','Ms Taylor'],['Where are interviews held: online or at the office?','online'],['How many minutes does an interview last? Write digits.',20+j],['Which quality does the company value?','teamwork']];
      } else if(code==='ENG11-ENVIRONMENT') {
        const bottles=30+j*3,trees=10+j,team=8+j;
        passage=`${n} leads a green project at ${place}. The team meets on ${day} at 9 a.m. It has ${team} volunteers. Last week they collected ${bottles} plastic bottles and planted ${trees} trees. They travelled by bicycle and used reusable bags. The main aim is to reduce waste. Ms Green teaches them how to compost. The project is funded by the school and lasts three months.`;
        fields=[['Who leads the project?',n],['Where does the project take place?',place],['On which day does the team meet?',day],['At what time does the team meet?','9 a.m.'],['How many volunteers are in the team? Write digits.',team],['How many plastic bottles did they collect? Write digits.',bottles],['How many trees did they plant? Write digits.',trees],['How did they travel? Copy the word after “by”.','bicycle'],['What kind of bags did they use? Copy the phrase.','reusable bags'],['What is the main aim? Copy the words after “to”.','reduce waste'],['Who teaches composting?','Ms Green'],['Who funds the project?','the school']];
      } else {
        const books=40+2*j,people=12+j,hours=2+j%3;
        const activity=code==='ENG10-COMMUNITY'?'community fair':'reading club';
        passage=`${n} organises a ${activity} at ${place}. It takes place on ${day} at 8 a.m. There are ${people} volunteers. They collect ${books} books for children. Each meeting lasts ${hours} hours. The library provides tables, and Ms Brown brings snacks. Students arrive by bus. Participation is free. The main goal is to support local children.`;
        fields=[['Who organises the event?',n],['What activity is organised? Copy the phrase.',activity],['Where does the event take place?',place],['On which day does it take place?',day],['At what time does it start?','8 a.m.'],['How many volunteers are there? Write digits.',people],['How many books do they collect? Write digits.',books],['How many hours does a meeting last? Write digits.',hours],['Who provides the tables?','the library'],['Who brings snacks?','Ms Brown'],['How do students arrive? Copy the word after “by”.','bus'],['What is the main goal? Copy the words after “to”.','support local children']];
      }
      fields.forEach(([ask,answer],i)=>add(`Đọc đoạn văn và trả lời ngắn bằng đúng thông tin tiếng Anh trong đoạn; không thêm câu dẫn. ${passage}\nQuestion: ${ask}`,answer,`Đoạn văn nêu trực tiếp: ${answer}.`,code==='ENG12-CAREERS'?'Đọc hiểu thông tin tuyển dụng':code==='ENG11-ENVIRONMENT'?'Đọc hiểu chủ đề môi trường':'Đọc hiểu chủ đề cộng đồng',1+Math.floor(i/3)));
    }
  } else if(code==='ENG11-WRITING') {
    for(let j=0;j<20;j++) {
      const n=NAMES[j],p=PLACES[j];
      const items=[
        [`If ${n} plants more trees at ${p}, the air ___ cleaner. (will be / would be)`,'will be','Điều kiện loại 1: if + hiện tại đơn, mệnh đề chính will + động từ.','Câu điều kiện loại 1'],
        [`If ${n} had more time, the project at ${p} ___ larger. (would be / will be)`,'would be','Điều kiện loại 2: if + quá khứ đơn, would + động từ.','Câu điều kiện loại 2'],
        [`${n} recycles paper at ${p} ___ it saves resources. (because / although)`,'because','Because nối với mệnh đề chỉ nguyên nhân.','Liên từ chỉ nguyên nhân'],
        [`It rained at ${p}; ___, ${n} continued the clean-up. (however / therefore)`,'however','However diễn tả tương phản: mưa nhưng vẫn tiếp tục.','Liên từ chỉ tương phản'],
        [`${n} saved water at ${p}; ___, the water bill fell. (therefore / however)`,'therefore','Therefore diễn tả kết quả: tiết kiệm nước nên hóa đơn giảm.','Liên từ chỉ kết quả'],
        [`The bottles at ${p} were ___ by ${n}. (collect)`,'collected','Bị động: were + quá khứ phân từ collected.','Câu bị động'],
        [`${n} enjoys ___ trees at ${p}. (plant)`,'planting','Sau enjoy dùng V-ing.','Danh động từ'],
        [`${n} decided ___ more trees at ${p}. (to plant / planting)`,'to plant','Sau decide dùng to-infinitive.','Động từ nguyên mẫu có to'],
        [`The project at ${p}, ___ ${n} started, reduces waste. (which / who)`,'which','Which thay cho project chỉ vật trong mệnh đề quan hệ.','Đại từ quan hệ which'],
        [`${n} is responsible ___ recycling at ${p}. (for / with)`,'for','Cấu trúc responsible for.','Giới từ trong bài viết'],
        [`There are ___ plastic bags at ${p} now than last year, thanks to ${n}. (fewer / less)`,'fewer','Bags là danh từ đếm được số nhiều; dùng fewer.','Lượng từ'],
        [`${n} uses a reusable bottle at ${p} in order ___ waste. (to reduce / reducing)`,'to reduce','Cấu trúc in order to + động từ chỉ mục đích.','Mệnh đề chỉ mục đích'],
      ];
      items.forEach(([text,answer,solution,focus],i)=>add(`Luyện cấu trúc viết về môi trường: điền hoặc chọn phần còn thiếu, chỉ nhập phần đó. ${text}`,answer,solution,focus,2+Math.floor(i/4)));
    }
  } else if(code==='ENG12-SPEAKING') {
    for(let j=0;j<20;j++) {
      const role=['designer','accountant','technician','assistant','developer'][j%5],n=NAMES[j],company=`${PLACES[j]} Services`;
      const items=[
        ['The interviewer greets you. Complete: “Good morning. It is nice to ___ you.” (meet / make)','meet','Nice to meet you là lời chào khi gặp lần đầu.','Chào hỏi trong phỏng vấn'],
        ['Complete your thanks: “Thank you for ___ me to this interview.” (invite)','inviting','Sau giới từ for dùng V-ing: inviting.','Cảm ơn trong phỏng vấn'],
        ['You did not hear a question. Complete: “Could you ___ that, please?” (repeat / repair)','repeat','Could you repeat that, please? là yêu cầu nhắc lại lịch sự.','Yêu cầu nhắc lại'],
        ['You want clarification. Complete: “Could you explain what you ___ by that?” (mean / mind)','mean','What you mean by that hỏi rõ ý của người nói.','Yêu cầu làm rõ'],
        ['Complete: “I am interested ___ this position.” (in / on)','in','Cấu trúc interested in.','Trình bày nguyện vọng nghề nghiệp'],
        ['Complete: “I have experience ___ working with customers.” (in / at)','in','Have experience in + V-ing.','Trình bày kinh nghiệm'],
        ['Complete: “One of my strengths ___ teamwork.” (is / are)','is','Chủ ngữ one là số ít, dùng is.','Trình bày điểm mạnh'],
        ['Complete: “I look forward to ___ from you.” (hear)','hearing','To là giới từ trong look forward to, sau đó dùng V-ing.','Kết thúc phỏng vấn'],
        ['Ask about training: “Could you tell me ___ about your training programme?” (more / many)','more','Tell me more about... là cách hỏi thêm thông tin.','Đặt câu hỏi cho nhà tuyển dụng'],
        ['State availability: “I am available ___ start next Monday.” (to / for)','to','Available to + động từ.','Thông báo thời gian có thể làm việc'],
        ['Show willingness: “I would be happy ___ learn new skills.” (to / of)','to','Be happy to + động từ.','Thể hiện tinh thần học hỏi'],
        ['Close politely: “Thank you for your time and ___.” (consideration / consider)','consideration','Sau your cần danh từ consideration trong cụm kết thư lịch sự.','Giao tiếp lịch sự'],
      ];
      items.forEach(([text,answer,solution,focus],i)=>add(`Tình huống: ${n} dự phỏng vấn vị trí ${role} tại ${company}. Chỉ nhập từ hoặc phần còn thiếu. ${text}`,answer,solution,focus,1+Math.floor(i/3)));
    }
  } else throw new Error(`Unsupported English topic ${code}`);
  assert.equal(questions.length,240,code);
  assert.equal(new Set(questions.map(q=>q.text)).size,240,`Duplicate English questions in ${code}`);
  for(const q of questions) {
    assert.ok(q.answer.trim() && q.solution.trim() && q.focus.trim());
    assert.ok(!/[\x00-\x08\x0b-\x1f]/.test(q.text));
  }
  return questions;
}

const CANONICAL_MATH = {
 'Giá trị hàm số':'Tính giá trị của hàm số tại một điểm','Giá trị hàm bậc hai':'Tính giá trị của hàm số tại một điểm',
 'Tập xác định':'Tập xác định của hàm số','Đỉnh parabol':'Đỉnh của parabol',
 'Biệt thức delta':'Biệt thức và số nghiệm của phương trình bậc hai','Nghiệm kép':'Biệt thức và số nghiệm của phương trình bậc hai',
 'Giải phương trình bậc hai':'Giải phương trình bậc hai','Trung điểm':'Tọa độ trung điểm của đoạn thẳng',
 'Tích vô hướng':'Tích vô hướng của hai vectơ','Vectơ vuông góc':'Tích vô hướng của hai vectơ',
 'Tọa độ vectơ':'Tọa độ của vectơ','Khoảng cách':'Khoảng cách giữa hai điểm',
 'Định nghĩa logarit':'Tính giá trị biểu thức logarit','Logarit của tích':'Tính giá trị biểu thức logarit','Logarit tự nhiên':'Tính giá trị biểu thức logarit',
 'Điều kiện logarit':'Điều kiện xác định của hàm số logarit',
 'Nguyên hàm hằng số':'Nguyên hàm cơ bản','Nguyên hàm lũy thừa':'Nguyên hàm cơ bản',
 'Tích phân đa thức':'Tính tích phân bằng công thức Newton-Leibniz','Tích phân tổng':'Tính tích phân bằng công thức Newton-Leibniz',
 'Tích phân lũy thừa':'Tính tích phân bằng công thức Newton-Leibniz','Tích phân lượng giác':'Nguyên hàm lượng giác',
};
function gradesFor(code) {
  if(code.startsWith('MATH'))return [math.GRADES[code]];
  if(['ENG-TENSES','ENG-RELATIVE-CLAUSES','ENG-CONTEXT-VOCAB'].includes(code))return [10,11,12];
  return [Number(code.slice(3,5))];
}
function mathBank(code) {
  return math.generate(code,12).map(q=>({...q,text:q.text.replace(/^\[.*?\]/,PREFIX),
    focus:CANONICAL_MATH[q.focus]||q.focus,grade:math.GRADES[code],mode:'NumericRational'}));
}

function seed({apply=false}={}) {
  const cfg=readEnv();assert.equal(cfg.ASPNETCORE_ENVIRONMENT||'Development','Development');const db=cfg.MYSQL_DATABASE;
  const scopes=mysql(`SELECT n.center_id,c.center_code,n.subject_id,s.subject_code,n.node_id,n.node_code,n.node_name,MIN(q.question_id)
    FROM knowledge_nodes n JOIN centers c ON c.center_id=n.center_id JOIN subjects s ON s.center_id=n.center_id AND s.subject_id=n.subject_id
    JOIN questions q ON q.center_id=n.center_id AND q.primary_topic_node_id=n.node_id AND q.status='Active' AND q.is_deleted=0
    WHERE c.center_code IN ('EDUTWIN_A','EDUTWIN_B') AND s.subject_code IN ('MATH','ENG') AND n.is_deleted=0 AND n.is_active=1
    GROUP BY n.center_id,c.center_code,n.subject_id,s.subject_code,n.node_id,n.node_code,n.node_name ORDER BY c.center_code,s.subject_code,n.node_id;`,db)
    .trim().split(/\r?\n/).filter(Boolean).map(row=>{const [center,centerCode,subject,subjectCode,node,code,name,base]=row.split('\t');
      assert.match(node,/^\d+$/);assert.match(base,/^\d+$/);return {center,centerCode,subject,subjectCode,node,code,name,base};});
  assert.equal(scopes.length,36,'Expected 18 topics in each local demo center');
  const plan=scopes.flatMap(s=>gradesFor(s.code).map(grade=>({...s,grade,bank:s.subjectCode==='MATH'?mathBank(s.code):englishBank(s.code,grade)})));
  const idFor=(scope,i)=>(scope.subjectCode==='MATH'?930000000000:940000000000)+Number(scope.node)*10000+scope.grade*300+i+1;
  const ids=plan.flatMap(s=>s.bank.map((_,i)=>idFor(s,i)));assert.equal(new Set(ids).size,ids.length);
  const existingRows=mysql(`SELECT question_id,HEX(question_text) FROM questions WHERE question_id IN (${ids.join(',')});`,db).trim();
  const existing=new Map(existingRows?existingRows.split(/\r?\n/).map(row=>{const at=row.indexOf('\t');return [Number(row.slice(0,at)),Buffer.from(row.slice(at+1),'hex').toString('utf8')];}):[]);
  const statements=[],report=[];
  for(const scope of plan) {
    let added=0;
    scope.bank.forEach((q,i)=>{
      const id=idFor(scope,i);
      if(existing.has(id)){assert.equal(existing.get(id),q.text,'ID collision; refusing to overwrite');return;}
      const criteria=JSON.stringify({schemaVersion:'1.0',requiredIdeas:[q.focus],learningFocuses:[q.focus],commonErrors:[],
        scoringNotes:q.mode==='TextExact'?'Nhập đúng phần được yêu cầu; không cần viết cả câu.':'Đáp án số chính xác; chấp nhận phân số tương đương.'});
      statements.push(`INSERT INTO questions (question_id,center_id,subject_id,primary_topic_node_id,created_by_teacher_id,question_type,difficulty,grade_level,
        question_text,correct_answer,solution,expected_reasoning,grading_criteria,max_score,estimated_time_seconds,reasoning_required,language_code,status,
        visibility,has_image,created_at,updated_at,is_deleted,row_version,answer_evaluation_mode)
        SELECT ${id},center_id,subject_id,primary_topic_node_id,created_by_teacher_id,'ShortAnswer',${q.difficulty},${scope.grade},
        ${sqlString(q.text)},${sqlString(q.answer)},${sqlString(q.solution)},${sqlString(q.solution)},${sqlString(criteria)},10,${q.seconds},0,'vi','Active',
        'Shared',0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,1,${sqlString(q.mode)} FROM questions WHERE question_id=${scope.base} AND center_id=${sqlString(scope.center)};`);
      added++;
    });
    report.push({center:scope.centerCode,subject:scope.subjectCode,topic:scope.name,code:scope.code,grade:scope.grade,added});
  }
  const added=report.reduce((n,r)=>n+r.added,0);
  if(apply&&added)mysql(`START TRANSACTION;\n${statements.join('\n')}\nCOMMIT;`,db);
  return {applied:apply,added,math:report.filter(r=>r.subject==='MATH').reduce((n,r)=>n+r.added,0),
    english:report.filter(r=>r.subject==='ENG').reduce((n,r)=>n+r.added,0),topics:report};
}
if(require.main===module){const result=seed({apply:process.argv.includes('--apply')});fs.mkdirSync('scratch',{recursive:true});
  fs.writeFileSync('scratch/expanded-subject-banks-report.json',JSON.stringify(result,null,2));console.log(JSON.stringify(result,null,2));}
module.exports={englishBank,mathBank,seed};
