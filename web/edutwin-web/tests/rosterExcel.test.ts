import test from 'node:test';
import assert from 'node:assert/strict';
import X from 'xlsx';
import {readRosterExcel,rosterTemplate} from '../src/utils/rosterExcel.ts';
const cols=['Tên đăng nhập','Họ tên','Ngày sinh','Email','SĐT cá nhân','Khối','Tên lớp (phân cách ;)'];
function bytes(change?:(s:X.WorkSheet)=>void){
  const b=X.utils.book_new(),s=X.utils.aoa_to_sheet([cols,['demo','Học sinh',43831,'','0912345678',10,'']]);
  s.C2.z='dd/mm/yyyy';change?.(s);X.utils.book_append_sheet(b,s,'Danh_sach');
  return X.write(b,{type:'array',bookType:'xlsx'});
}
test('Excel roster keeps leading zero and converts Excel date independently of display format',()=>{
 const [row]=readRosterExcel(X,bytes(),cols);assert.equal(row[2],'2020-01-01');assert.equal(row[4],'0912345678');
});
test('roster rejects wrong role columns, formula cells and over-limit workbooks',()=>{
 assert.throws(()=>readRosterExcel(X,bytes(),[...cols,'Mã môn']),/Tiêu đề/);
 assert.throws(()=>readRosterExcel(X,bytes(s=>{s.B2={t:'s',v:'x',f:'"x"'}}),cols),/công thức/);
 assert.throws(()=>readRosterExcel(X,bytes(s=>{s.A102={t:'s',v:'x'};s['!ref']='A1:G102'}),cols),/100/);
});

for(const headers of [cols,[...cols.slice(0,5),'Mã môn']]){
 test('exported template preserves phone text format and Excel dates: '+headers[5],()=>{
   const book=rosterTemplate(X,headers), s=book.Sheets.Danh_sach;
   const encode=()=>X.write(book,{bookType:'xlsx',type:'array'});
   const saved=X.read(encode(),{type:'array',cellNF:true}).Sheets.Danh_sach;
   for(const n of [2,50,101]){assert.equal(saved['E'+n].z,'@');assert.equal(saved['C'+n].z,'yyyy-mm-dd');}
   assert.throws(()=>readRosterExcel(X,encode(),headers),/ít nhất một/);
   s.A2={t:'s',v:'demo'};s.B2={t:'s',v:'Demo'};
   s.E2.v='0912345601';s.C2={t:'n',v:40252,z:'m/d/yy'};
   for(const fmt of ['m/d/yy','General']){
     s.C2.z=fmt;
     const rows=readRosterExcel(X,encode(),headers);
     assert.equal(rows.length,1);assert.equal(rows[0][2],'2010-03-15');assert.equal(rows[0][4],'0912345601');
   }
   book.Workbook={WBProps:{date1904:true}};s.C2.v-=1462;
   assert.equal(readRosterExcel(X,encode(),headers)[0][2],'2010-03-15');
   for(const [value,expected] of [['15/03/2010','2010-03-15'],['3/4/2010','2010-04-03'],['29/02/2012','2012-02-29'],['2010-03-15','2010-03-15']]){
     s.C2={t:'s',v:value}; const [row]=readRosterExcel(X,encode(),headers);
     assert.equal(row[2],expected);assert.equal(row[4],'0912345601');
   }
   for(const value of ['31/04/2010','29/02/2010','03/04/10']){
     s.C2={t:'s',v:value};assert.throws(()=>readRosterExcel(X,encode(),headers),/Dòng 2: ngày sinh/);
   }
 });
}
