import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {backupState, bytesLabel, stageLabels, usageCostCard, usageSummary, workerStatus, usdLabel, utcDate} from '../src/utils/platformOperationsPresentation.ts';
import type {AiUsageGroup} from '../src/types/platformOperations.ts';
import {filterUsage, compareUsageCenters} from '../src/utils/platformOperationsPresentation.ts';

test('center/provider filters keep historical unknown separate and compute weighted metrics', () => {
  const rows = [group({centerId: 'a', calls: 2, failedCalls: 1, tokenReportedCalls: 2, totalTokens: 400, averageDurationMs: 1000}),
    group({centerId: 'b', provider: 'Groq', calls: 1, averageDurationMs: 4000}), group({calls: 3, averageDurationMs: 2000})];
  assert.equal(usageSummary(filterUsage(rows, 'a', '')).calls, 2);
  assert.equal(usageSummary(filterUsage(rows, 'unknown', '')).calls, 3);
  assert.equal(filterUsage(rows, 'a', 'Groq').length, 0);
  const comparisons = compareUsageCenters(rows, [{centerId: 'a', centerName: 'A'}, {centerId: 'b', centerName: 'B'}, {centerId: 'c', centerName: 'C'}]);
  assert.equal(comparisons.find(c => c.id === 'unknown')?.calls, 3);
  assert.equal(comparisons.find(c => c.id === 'c')?.calls, 0);
  assert.equal(usageSummary(rows).averageMs, 2000);
  assert.equal(rows[2].centerId, undefined);
});
const group = (patch: Partial<AiUsageGroup> = {}): AiUsageGroup => ({day: '2026-10-11T00:00:00', provider: 'Gemini', model: 'test-model', stage: 'visual', calls: 1, failedCalls: 0, tokenReportedCalls: 0, inputTokens: null, outputTokens: null, thinkingTokens: null, cachedTokens: null, totalTokens: null, pricedCalls: 0, estimatedUsd: null, averageDurationMs: 1000, ...patch});
test('unknown token/cost is never presented as zero', () => { assert.equal(usageSummary([group()]).totalTokens, null); assert.equal(usageSummary([group()]).estimatedUsd, null); assert.equal(usdLabel(null), 'Chưa xác minh giá'); });

test('unpriced calls show real average tokens rather than a made-up dollar amount', () => {
  const card = usageCostCard([group({calls: 3, tokenReportedCalls: 2, totalTokens: 300})]);
  assert.equal(card.value, '150');
  assert.match(card.label, /Token trung bình/);
  assert.match(card.note, /2\/3 lượt/);
  assert.equal(usageCostCard([group()]).value, 'Chưa có');
});

test('known partial prices and verified free prices are clearly distinguished', () => {
  const partial = usageCostCard([group({pricedCalls: 1, estimatedUsd: 0}), group()]);
  assert.equal(partial.label, 'Chi phí phần đã có giá');
  assert.match(partial.note, /chưa phải tổng chi phí/);
  assert.equal(usageCostCard([group({pricedCalls: 1, estimatedUsd: 0})]).label, 'Chi phí USD ước tính');
});

test('backup success becomes overdue using the configured threshold, not snapshot recency', () => {
  const backup = {status: 'Success', lastSuccessAt: '2026-12-01T00:00:00Z', lastAttemptAt: null,
    bytes: 10, sha256: null, lastRestoreVerifiedAt: null, restoreVerifiedSha256: null, lastRestoreStatus: null};
  const now = Date.parse('2026-12-02T00:00:00Z');
  assert.equal(backupState(backup, 12, now).label, 'Bản sao đã quá hạn');
  assert.equal(backupState(backup, 48, now).label, 'Có bản sao trong hạn');
  assert.equal(backupState({...backup, status: 'Failed'}, 48, now).label, 'Lượt mới nhất bị lỗi');
  assert.equal(backupState({...backup, lastSuccessAt: null}, 48, now).label, 'Chưa đủ thông tin');
});

test('tutor usage and backup metadata are labelled without overstating verification', () => {
  assert.equal(stageLabels.learning_path, 'Trợ giảng & hỗ trợ lộ trình');
  const page = readFileSync(new URL('../src/pages/PlatformOperationsPages.tsx', import.meta.url), 'utf8');
  assert.match(page, /không tự xác minh file backup còn tồn tại/);
  assert.match(page, /role="alert" data-toast-mirror="off"/);
  assert.match(page, /data.backup.lastRestoreStatus === 'Success'/);
});

test('audit date controls name local time while requests explicitly convert to UTC', () => {
  const page = readFileSync(new URL('../src/pages/PlatformAuditLogsPage.tsx', import.meta.url), 'utf8');
  assert.match(page, /Từ thời điểm \(giờ địa phương\)/);
  assert.match(page, /Đến thời điểm \(giờ địa phương\)/);
  assert.doesNotMatch(page, /thời điểm \(UTC\)/);
  assert.match(page, /new Date\(fromUtc\).toISOString\(\)/);
});

test('manager dialogs and child dialogs support both themes', () => {
  const modal = readFileSync(new URL('../src/components/CenterManagersModal.tsx', import.meta.url), 'utf8');
  assert.equal((modal.match(/bg-white dark:bg-slate-900/g) ?? []).length, 4);
  assert.doesNotMatch(modal, /className="bg-slate-900/);
  assert.match(modal, /hover:text-slate-900 dark:hover:text-white/);
});
test('provider total is not added a second time to token components', () => { const result = usageSummary([group({inputTokens: 100, outputTokens: 20, thinkingTokens: 10, cachedTokens: 40, totalTokens: 130, tokenReportedCalls: 1})]); assert.equal(result.totalTokens, 130); });
test('latency is weighted by calls, not by number of groups', () => { assert.equal(usageSummary([group({calls: 3, averageDurationMs: 1000}), group({averageDurationMs: 5000})]).averageMs, 2000); });
test('partial priced coverage and genuine free estimate remain distinct', () => { const result = usageSummary([group({pricedCalls: 1, estimatedUsd: 0}), group()]); assert.equal(result.calls, 2); assert.equal(result.pricedCalls, 1); assert.equal(result.estimatedUsd, 0); });
test('storage unknown, zero and binary units', () => { assert.equal(bytesLabel(null), 'Chưa đo được'); assert.equal(bytesLabel(0), '0 B'); assert.equal(bytesLabel(1024), '1 KiB'); });
test('MySQL UTC timestamps without a suffix are read as UTC', () => { assert.equal(utcDate('2026-10-11T12:00:00').toISOString(), '2026-10-11T12:00:00.000Z'); });
test('worker heartbeat unknown and stale are explicit', () => { const now = Date.parse('2026-10-11T12:00:00Z'); assert.equal(workerStatus(null, now), 'Chưa có tín hiệu'); assert.equal(workerStatus('2026-10-11T11:54:59', now), 'Tín hiệu đã cũ'); assert.equal(workerStatus('2026-10-11T11:59:00', now), 'Đang hoạt động'); });
test('all operational routes have separate capability guards and no hidden-tab polling', () => { const app = readFileSync(new URL('../src/App.tsx', import.meta.url), 'utf8'); for (const name of ['platformOperationsRead', 'platformAiUsageRead', 'platformStorageRead']) assert.ok(app.includes(`allOf={[permissions.${name}]}`)); const page = readFileSync(new URL('../src/pages/PlatformOperationsPages.tsx', import.meta.url), 'utf8'); assert.equal((page.match(/refetchIntervalInBackground: false/g) ?? []).length, 3); });
