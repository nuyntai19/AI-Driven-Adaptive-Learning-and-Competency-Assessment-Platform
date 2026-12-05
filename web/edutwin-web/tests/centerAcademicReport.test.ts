import assert from 'node:assert/strict';
import test from 'node:test';
import { buildCenterReportWorkbook, summarizeCenterRows, type CenterReportStudent } from '../src/utils/centerAcademicReport.ts';
const row = (overrides: Partial<CenterReportStudent> = {}): CenterReportStudent => ({classId:'c',studentId:'s',fullName:'Student',username:'s',assigned:0,submitted:0,overdue:0,finalCount:0,finalScoreTotal:0,averageScore:null,needsSupport:false,...overrides});
test('center report uses target/grade weighted denominators and distinct students',()=>{
  const s=summarizeCenterRows([row({assigned:1,submitted:1,finalCount:1,finalScoreTotal:0}),row({classId:'c2',assigned:9,submitted:0,finalCount:2,finalScoreTotal:18,needsSupport:true})]);
  assert.equal(s.students,1);assert.equal(s.completionRate,10);assert.equal(s.averageScore,6);assert.equal(s.supportCount,1);
});
test('no evidence is null, not zero; final zero remains zero',()=>{
  assert.equal(summarizeCenterRows([]).averageScore,null);assert.equal(summarizeCenterRows([]).completionRate,null);
  assert.equal(summarizeCenterRows([row({finalCount:1})]).averageScore,0);
});
test('workbook preserves scope, missing scores and text safety',async()=>{
  const book=await buildCenterReportWorkbook({centerName:'A',generatedAt:'2026-01-01',classes:[],students:[row({fullName:'=1+1'})]},'Math 10');
  assert.deepEqual(book.SheetNames,['Tong_quan','So_sanh_lop','Hoc_sinh_theo_lop']);
  assert.equal(book.Sheets.Tong_quan.B3.v,'Math 10');
  assert.equal(book.Sheets.Hoc_sinh_theo_lop.A2.t,'s');assert.equal(book.Sheets.Hoc_sinh_theo_lop.A2.f,undefined);
});
