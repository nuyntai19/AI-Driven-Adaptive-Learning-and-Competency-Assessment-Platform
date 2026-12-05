import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import type { PlatformAiUsageData } from '../types/platformOperations';
import { buildAiUsageReport, downloadAiUsageWorkbook } from '../utils/platformAiUsageReport';
import { compareUsageCenters, opsTime } from '../utils/platformOperationsPresentation';
import './platformAiUsageReport.css';

export function PlatformAiUsageReportModal({data, initialCenter, initialProvider, onClose}: {
  data: PlatformAiUsageData; initialCenter: string; initialProvider: string; onClose: () => void;
}) {
  const [snapshot] = useState(() => data);
  const [exportedAt] = useState(() => new Date().toISOString());
  const [center, setCenter] = useState(initialCenter);
  const [provider, setProvider] = useState(initialProvider);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const dialog = useRef<HTMLDivElement>(null);
  const report = buildAiUsageReport(snapshot, center, provider, exportedAt);
  const centers = compareUsageCenters(snapshot.groups, snapshot.centers ?? []);
  const number = (n: number | null) => n == null ? 'Chưa có' : n.toLocaleString('vi-VN', {maximumFractionDigits: 2});
  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null;
    dialog.current?.focus();
    const handle = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
      if (event.key === 'Tab') {
        const items = [...(dialog.current?.querySelectorAll<HTMLElement>('button:not(:disabled), select') ?? [])];
        const first = items[0]; const last = items[items.length - 1];
        if (event.shiftKey && (document.activeElement === first || document.activeElement === dialog.current)) {event.preventDefault(); last?.focus();}
        else if (!event.shiftKey && document.activeElement === last) {event.preventDefault(); first?.focus();}
      }
    };
    document.addEventListener('keydown', handle);
    return () => {document.removeEventListener('keydown', handle); previous?.focus();};
  }, [onClose]);
  return createPortal(<div className="ai-report-overlay" onClick={e => {if (e.target === e.currentTarget && !busy) onClose();}}>
    <div className="ai-report-dialog" role="dialog" aria-modal="true" aria-labelledby="ai-report-title" tabIndex={-1} ref={dialog}>
      <div className="ai-report-controls"><h2 id="ai-report-title">Xuất báo cáo sử dụng AI</h2><button onClick={onClose} disabled={busy}>Đóng</button>
        <label>Phạm vi trung tâm<select aria-label="Trung tâm xuất báo cáo" value={center} onChange={e => setCenter(e.target.value)}>
          <option value="">Tất cả trung tâm</option>{centers.filter(c => c.id !== 'unknown').map(c => <option key={c.id} value={c.id}>{c.name}</option>)}<option value="unknown">Chưa xác định trung tâm</option></select></label>
        <label>Provider<select aria-label="Provider xuất báo cáo" value={provider} onChange={e => setProvider(e.target.value)}><option value="">Tất cả</option><option>Gemini</option><option>Groq</option></select></label>
        <p>Khoảng xem theo trang hiện tại. Bản in chỉ gồm báo cáo, không gồm sidebar. Chọn “Lưu dưới dạng PDF” trong hộp thoại in.</p>
        <button disabled={busy} onClick={async () => {setBusy(true); setError(''); try {await downloadAiUsageWorkbook(report);} catch {setError('Không xuất được Excel. Vui lòng thử lại.');} finally {setBusy(false);}}}>{busy ? 'Đang xuất…' : 'Xuất Excel (.xlsx)'}</button>
        <button disabled={busy} onClick={() => window.print()}>In / Lưu PDF</button>
        {error && <p role="alert">{error}</p>}
      </div>
      <article className="ai-report-paper" data-ai-usage-report>
        <h1>BÁO CÁO SỬ DỤNG AI — EDUTWIN</h1>
        <p><strong>Phạm vi:</strong> {report.scope} — <strong>Provider:</strong> {report.provider}</p>
        <p><strong>Khoảng dữ liệu (UTC):</strong> {report.fromUtc} → {report.toUtc}</p>
        <p><strong>Thời điểm xuất:</strong> {opsTime(report.exportedAt)} — <strong>Bắt đầu ghi nhận:</strong> {opsTime(report.recordingStartedAt)}</p>
        <h2>Tổng quan</h2>
        <p>Lượt gọi: <strong>{number(report.total.calls)}</strong>; không thành công: <strong>{number(report.total.failed)}</strong>; token đã báo: <strong>{number(report.total.totalTokens)}</strong>; độ bao phủ token: <strong>{report.total.reportedCalls}/{report.total.calls} lượt</strong>.</p>
<p>Phản hồi trung bình: <strong>{report.total.averageMs == null ? 'Chưa có' : `${number(report.total.averageMs / 1000)} giây`}</strong>. Chi phí phần đã có giá: <strong>{report.total.estimatedUsd == null ? 'Chưa xác minh giá' : `${report.total.estimatedUsd.toLocaleString('vi-VN', {maximumFractionDigits: 8})} USD`}</strong> ({report.total.pricedCalls}/{report.total.calls} lượt có giá).</p>
        <h2>So sánh theo trung tâm</h2><div className="ai-report-table-wrap"><table><thead><tr><th>Trung tâm</th><th>Lượt gọi</th><th>Token đã báo</th><th>Có token</th><th>Không thành công</th><th>Phản hồi TB (giây)</th></tr></thead><tbody>{report.centers.map(c => <tr key={c.id}><td>{c.name}</td><td>{number(c.calls)}</td><td>{number(c.totalTokens)}</td><td>{c.reportedCalls}/{c.calls}</td><td>{c.calls ? `${number(c.failed / c.calls * 100)}% (${c.failed}/${c.calls})` : '—'}</td><td>{c.averageMs == null ? 'Chưa có' : number(c.averageMs / 1000)}</td></tr>)}</tbody></table></div>
        <h2>Chi tiết theo ngày (UTC), model và giai đoạn</h2>
        {report.details.length === 0 ? <p>Chưa có lượt gọi trong phạm vi đã chọn.</p> : <div className="ai-report-table-wrap"><table><thead><tr><th>Trung tâm</th><th>Ngày</th><th>Provider / Model</th><th>Giai đoạn</th><th>Lượt / không thành công</th><th>Token / lượt có báo cáo</th><th>Phản hồi TB (giây)</th></tr></thead><tbody>{report.details.map(g => <tr key={`${g.centerId}:${g.day}:${g.provider}:${g.model}:${g.stage}`}><td>{g.centerName}</td><td>{g.day.slice(0,10)}</td><td>{g.provider}<br/>{g.model}</td><td>{g.stageName}</td><td>{g.calls} / {g.failedCalls}</td><td>{number(g.totalTokens)} / {g.tokenReportedCalls}</td><td>{number(g.averageDurationMs / 1000)}</td></tr>)}</tbody></table></div>}
        <h2>Phạm vi và giới hạn dữ liệu</h2><ul>{report.notes.map(n => <li key={n}>{n}</li>)}</ul>
      </article>
    </div>
  </div>, document.body);
}
