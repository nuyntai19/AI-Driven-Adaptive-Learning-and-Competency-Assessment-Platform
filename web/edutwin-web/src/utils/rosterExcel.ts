import type * as SheetJS from 'xlsx';

function normalizeBirthDate(text: string, line: number) {
  const value=text.trim().replace(/^'/,'');
  if(!value) return '';
  const vn=/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(value);
  const iso=vn ? [vn[3],vn[2].padStart(2,'0'),vn[1].padStart(2,'0')].join('-') : value;
  if(/^\d{4}-\d{2}-\d{2}$/.test(iso) && !iso.startsWith('0000-')){
    const day=new Date(iso+'T00:00:00Z');
    if(Number.isFinite(day.getTime()) && day.toISOString().slice(0,10)===iso) return iso;
  }
  throw Error('Dòng '+line+': ngày sinh không hợp lệ. Dùng ô ngày Excel, DD/MM/YYYY hoặc YYYY-MM-DD.');
}

export function rosterTemplate(x: typeof SheetJS, headers: string[]) {
  const book=x.utils.book_new(), sheet=x.utils.aoa_to_sheet([headers]);
  sheet['!cols']=headers.map(()=>({wch:25}));
  sheet['!ref']=x.utils.encode_range({s:{r:0,c:0},e:{r:100,c:headers.length-1}});
  for(let n=2;n<=101;n++){
    sheet['C'+n]={t:'s',v:'',z:'yyyy-mm-dd'};
    sheet['E'+n]={t:'s',v:'',z:'@'};
  }
  x.utils.book_append_sheet(book,sheet,'Danh_sach');
  return book;
}

// Keep the xlsx library lazy-loaded in production; accept the same implementation in tests.
export function readRosterExcel(x: typeof SheetJS, bytes: ArrayBuffer, headers: string[]) {
  const book=x.read(bytes,{type:'array',sheetRows:102,cellFormula:true,cellNF:true,cellDates:false});
  const sheet=book.Sheets[book.SheetNames[0]];
  if(!sheet) throw Error("Tệp không có trang tính.");
  const range=x.utils.decode_range(sheet["!fullref"] || sheet["!ref"] || "A1");
  if(range.e.r>100 || range.e.c>=headers.length) throw Error("Tối đa 100 dòng, không thêm cột ngoài mẫu.");
  if(Object.values(sheet).some(cell=>cell && typeof cell==="object" && "f" in cell)) throw Error("Không dùng công thức Excel trong danh sách.");
  const grid=x.utils.sheet_to_json<string[]>(sheet,{range:0,header:1,raw:false,defval:"",blankrows:true});
  if(!headers.every((c,i)=>grid[0]?.[i]===c)) throw Error("Tiêu đề không đúng. Hãy tải file mẫu của đúng loại tài khoản.");
  const data=grid.slice(1);
  // Formatted empty template rows aren't people. Preserve interior row numbers for validation.
  while(data.length && !data[data.length-1].some(v=>String(v).trim())) data.pop();
  data.forEach((row,i)=>{
    const cell=sheet[x.utils.encode_cell({r:i+1,c:2})];
    if(cell?.t==="n"){
      const d=x.SSF.parse_date_code(cell.v,{date1904:!!book.Workbook?.WBProps?.date1904});
      if(!d || d.d<1 || (d.y===1900 && d.m===2 && d.d===29)) throw Error("Ngày sinh không hợp lệ ở dòng "+(i+2));
      row[2]=[String(d.y).padStart(4,"0"),String(d.m).padStart(2,"0"),String(d.d).padStart(2,"0")].join("-");
    }
    row[2]=normalizeBirthDate(row[2] || '',i+2);
    if(row[4]) row[4]=row[4].trim().replace(/^'(?=\+?\d)/,'');
    if(!row[0]?.trim() || !row[1]?.trim()) throw Error("Dòng "+(i+2)+": thiếu tên đăng nhập hoặc họ tên.");
  });
  if(!data.length) throw Error("Tệp mới có tiêu đề; hãy nhập ít nhất một người.");
  return data;
}
