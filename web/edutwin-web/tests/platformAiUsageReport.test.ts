import test from 'node:test';
import assert from 'node:assert/strict';
import * as XLSX from 'xlsx';
import {buildAiUsageReport, buildAiUsageWorkbook} from '../src/utils/platformAiUsageReport.ts';
import type {PlatformAiUsageData, AiUsageGroup} from '../src/types/platformOperations.ts';
const group = (patch: Partial<AiUsageGroup> = {}): AiUsageGroup => ({day:'2026-12-05T00:00:00',provider:'Gemini',model:'test-model',stage:'grading',calls:2,failedCalls:1,tokenReportedCalls:1,inputTokens:100,outputTokens:50,thinkingTokens:null,cachedTokens:null,totalTokens:150,pricedCalls:0,estimatedUsd:null,averageDurationMs:2000,...patch});
const data: PlatformAiUsageData = {fromUtc:'2026-11-28T00:00:00Z',toUtc:'2026-12-05T16:00:00Z',recordingStartedAt:null,droppedCallsSinceProcessStart:1,processStartedAt:'2026-12-05T00:00:00Z',centers:[{centerId:'a',centerName:'A'},{centerId:'b',centerName:'B'}],groups:[group({centerId:'a'}),group({calls:1,failedCalls:0,averageDurationMs:5000}),group({centerId:'b',provider:'Groq',totalTokens:null,tokenReportedCalls:0})]};
test('report separates unknown, preserves all scope and uses weighted duration',()=>{
  const r=buildAiUsageReport(data,'','','2026-12-05T16:00:00Z');
  assert.equal(r.total.calls,5); assert.equal(r.centers.find(c=>c.id==='unknown')?.calls,1);
  assert.equal(r.total.averageMs,2600); assert.equal(r.total.totalTokens,300);
  assert.equal(r.total.estimatedUsd,null); assert.equal(data.groups[1].centerId,undefined);
});
test('center and provider compose, including an explicit empty report',()=>{
  assert.equal(buildAiUsageReport(data,'a','Gemini').total.calls,2);
  const empty=buildAiUsageReport(data,'a','Groq'); assert.equal(empty.total.calls,0); assert.equal(empty.details.length,0); assert.equal(empty.centers.length,1); assert.equal(empty.total.averageMs,null);
  assert.equal(buildAiUsageReport(data,'unknown','Gemini').total.calls,1);
  assert.throws(()=>buildAiUsageReport(data,'invalid'));
});
test('workbook round trip preserves numeric values, unknown attribution and missing cells',async()=>{
  const report=buildAiUsageReport(data); const book=await buildAiUsageWorkbook(report);
  const bytes=XLSX.write(book,{type:'array',bookType:'xlsx'});
  const saved=XLSX.read(bytes,{type:'array'});
  assert.deepEqual(saved.SheetNames,['Tong_quan','Theo_trung_tam','Chi_tiet']);
  const rows=XLSX.utils.sheet_to_json<(string|number|null)[]>(saved.Sheets.Theo_trung_tam,{header:1,defval:null});
  assert.equal(rows[1][2],2); assert.equal(rows[1][4],.5); assert.equal(rows[1][9],null);
  assert.equal(rows[3][0],'Chưa xác định trung tâm'); assert.equal(rows[3][2],1);
  assert.equal(saved.Sheets.Theo_trung_tam.E2.z,undefined); // number retained without relying on rendered string
});
test('spreadsheet names beginning with formula characters stay literal strings',async()=>{
  const r=buildAiUsageReport({...data,centers:[{centerId:'a',centerName:'=HYPERLINK("bad")'}]},'a');
  const book=await buildAiUsageWorkbook(r);
  assert.equal(book.Sheets.Theo_trung_tam.A2.t,'s'); assert.equal(book.Sheets.Theo_trung_tam.A2.f,undefined);
});
