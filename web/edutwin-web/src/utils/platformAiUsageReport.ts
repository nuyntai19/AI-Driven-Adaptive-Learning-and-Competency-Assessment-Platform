import type { PlatformAiUsageData } from '../types/platformOperations.ts';
import { compareUsageCenters, filterUsage, stageLabels, usageSummary } from './platformOperationsPresentation.ts';

export function buildAiUsageReport(data: PlatformAiUsageData, center = '', provider = '', exportedAt = new Date().toISOString()) {
  const catalog = compareUsageCenters(data.groups, data.centers ?? []);
  if (!catalog.some(c => c.id === 'unknown')) catalog.push({id: 'unknown', name: 'Chưa xác định trung tâm', ...usageSummary([])});
  if (center && !catalog.some(c => c.id === center)) throw new Error('Phạm vi trung tâm không hợp lệ.');
  const groups = filterUsage(data.groups, center, provider);
  const centers = catalog.filter(c => !center || c.id === center).map(c => ({id: c.id, name: c.name,
    ...usageSummary(groups.filter(g => (g.centerId ?? 'unknown') === c.id))}));
  return { exportedAt, fromUtc: data.fromUtc, toUtc: data.toUtc, recordingStartedAt: data.recordingStartedAt,
    scope: center ? catalog.find(c => c.id === center)!.name : 'Tất cả trung tâm (bao gồm nhóm chưa xác định)',
    provider: provider || 'Tất cả', total: usageSummary(groups), centers,
    details: groups.map(g => ({...g, centerName: catalog.find(c => c.id === (g.centerId ?? 'unknown'))!.name,
      stageName: stageLabels[g.stage] ?? g.stage})),
    notes: [
      'Nguồn: metadata provider đã ghi nhận trong EduTwin; số lượt gọi không phải số câu hỏi hoặc số học sinh.',
      'Dữ liệu chưa xác định trung tâm được tách riêng, không suy đoán hoặc gán hồi tố.',
      'Token thiếu metadata không phải 0. Token tổng lấy từ provider, không cộng trùng input/cached/thinking.',
      'Thời gian trung bình có trọng số theo lượt gọi, gồm các outcome; không gồm thời gian chờ hàng đợi.',
      'Chi phí chỉ là phần có đơn giá xác minh, không phải hóa đơn; thiếu giá không phải miễn phí.',
      `Metadata bị bỏ lỡ từ lần khởi động tiến trình: ${data.droppedCallsSinceProcessStart} (toàn tiến trình, không phân bổ theo trung tâm).`,
      'Báo cáo là ảnh chụp dữ liệu đã tải tại thời điểm mở hộp xuất; không gọi AI để tạo số liệu.'
    ] };
}
export type AiUsageReport = ReturnType<typeof buildAiUsageReport>;

export async function buildAiUsageWorkbook(report: AiUsageReport) {
  const XLSX = await import('xlsx');
  const book = XLSX.utils.book_new();
  const add = (name: string, rows: (string | number | null)[][], widths: number[], filter = false) => {
    const sheet = XLSX.utils.aoa_to_sheet(rows);
    sheet['!cols'] = widths.map(wch => ({wch}));
    if (filter && rows.length > 1) sheet['!autofilter'] = {ref: XLSX.utils.encode_range({s: {r: 0, c: 0}, e: {r: rows.length - 1, c: rows[0].length - 1}})};
    XLSX.utils.book_append_sheet(book, sheet, name);
  };
  const t = report.total;
  add('Tong_quan', [
    ['BÁO CÁO SỬ DỤNG AI EDUTWIN'], ['Thời điểm xuất (UTC)', report.exportedAt],
    ['Từ (UTC)', report.fromUtc], ['Đến (UTC)', report.toUtc], ['Phạm vi', report.scope], ['Provider', report.provider],
    ['Bắt đầu ghi nhận (UTC)', report.recordingStartedAt ?? 'Chưa ghi nhận'],
    ['Lượt gọi', t.calls], ['Không thành công / hủy / giới hạn tốc độ', t.failed],
    ['Token đã báo', t.totalTokens], ['Lượt có metadata token', t.reportedCalls],
    ['Token trung bình / lượt có báo cáo', t.reportedCalls ? t.totalTokens! / t.reportedCalls : null],
    ['Phản hồi trung bình (ms)', t.averageMs], ['Lượt có giá xác minh', t.pricedCalls],
    ['Chi phí phần đã có giá (USD)', t.estimatedUsd], [], ['GHI CHÚ'], ...report.notes.map(n => [n])
  ], [56, 95]);
  add('Theo_trung_tam', [['Trung tâm', 'Mã định danh', 'Lượt gọi', 'Không thành công', 'Tỷ lệ không thành công', 'Token đã báo', 'Lượt có metadata token', 'Phản hồi TB (ms)', 'Lượt có giá', 'Chi phí phần có giá (USD)'],
    ...report.centers.map(c => [c.name, c.id, c.calls, c.failed, c.calls ? c.failed / c.calls : null, c.totalTokens, c.reportedCalls, c.averageMs, c.pricedCalls, c.estimatedUsd])
  ], [38, 38, 14, 20, 26, 20, 26, 23, 18, 30], true);
  add('Chi_tiet', [['Trung tâm', 'Ngày (UTC)', 'Provider', 'Model', 'Giai đoạn', 'Lượt gọi', 'Không thành công', 'Lượt có token', 'Input', 'Output', 'Thinking', 'Cached', 'Tổng token', 'Phản hồi TB (ms)', 'Lượt có giá', 'Chi phí phần có giá (USD)'],
    ...report.details.map(g => [g.centerName, g.day.slice(0, 10), g.provider, g.model, g.stageName, g.calls, g.failedCalls, g.tokenReportedCalls, g.inputTokens, g.outputTokens, g.thinkingTokens, g.cachedTokens, g.totalTokens, g.averageDurationMs, g.pricedCalls, g.estimatedUsd])
  ], [38, 16, 15, 32, 34, 14, 20, 18, 18, 18, 18, 18, 20, 24, 18, 30], true);
  const comparison = book.Sheets.Theo_trung_tam;
  for (let r = 1; r <= report.centers.length; r++) { const cell = comparison[XLSX.utils.encode_cell({r, c: 4})]; if (cell?.t === 'n') cell.z = '0.0%'; }
  return book;
}

export async function downloadAiUsageWorkbook(report: AiUsageReport) {
  const XLSX = await import('xlsx');
  const book = await buildAiUsageWorkbook(report);
  XLSX.writeFile(book, `EduTwin_AI_${report.exportedAt.replace(/[:.]/g, '-')}.xlsx`, {compression: true});
}
