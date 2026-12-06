import { useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { createPortal } from 'react-dom';
import { Link } from 'react-router-dom';
import { httpClient } from '../api/httpClient';
import { useAuthStore } from '../stores/authStore';
import { SafeErrorPanel } from '../components/centerManager';
import { summarizeCenterRows, buildCenterReportWorkbook, centerReportNotes, type CenterAcademicReport } from '../utils/centerAcademicReport';
import '../components/centerReports.css';
import { useModalAccessibility } from '../utils/useModalAccessibility';

type Filters = { academicYear: string; subjectId: string; classId: string; gradeLevel: string; from: string; until: string };
const empty: Filters = { academicYear: '', subjectId: '', classId: '', gradeLevel: '', from: '', until: '' };
const score = (value: number | null, suffix = '') => value == null ? 'Chưa có dữ liệu' : `${value.toFixed(1)}${suffix}`;
export function CenterReportsPage() {
  const user = useAuthStore(s => s.user);
  const [draft, setDraft] = useState<Filters>(empty);
  const [filters, setFilters] = useState<Filters>(empty);
  const [classPage, setClassPage] = useState(1);
  const [studentPage, setStudentPage] = useState(1);
  const applyFilters = (next: Filters) => { setClassPage(1); setStudentPage(1); setFilters(next); };
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [printing, setPrinting] = useState(false);
  const printRef = useRef<HTMLDivElement>(null);
  useModalAccessibility({ isOpen: printing, onClose: () => setPrinting(false), containerRef: printRef });
  const get = async (values: Filters, signal: AbortSignal) => (await httpClient.get<{data: CenterAcademicReport}>('/center-reports', { signal, params: Object.fromEntries(Object.entries(values).filter(([, v]) => v !== '')) })).data.data;
  const catalog = useQuery({ queryKey: ['center-report-catalog', user?.centerId, user?.userId], queryFn: ({signal}) => get(empty, signal), enabled: user?.accountType === 'CenterManager' });
  const query = useQuery({ queryKey: ['center-academic-report', user?.centerId, user?.userId, filters], queryFn: ({signal}) => get(filters, signal), enabled: user?.accountType === 'CenterManager' });
  const report = query.data;
  const classes = catalog.data?.classes ?? [];
  const subjects = [...new Map(classes.map(c => [c.subjectId, c.subjectName])).entries()];
  const scope = [filters.academicYear || 'Tất cả năm học', subjects.find(s => s[0] === filters.subjectId)?.[1] || 'Tất cả môn', filters.gradeLevel ? `Khối ${filters.gradeLevel}` : 'Tất cả khối', classes.find(c => c.classId === filters.classId)?.className || 'Tất cả lớp', filters.from || filters.until ? `${filters.from || 'Không giới hạn'} → ${filters.until || 'Không giới hạn'} (UTC)` : 'Toàn bộ thời gian'].join(' · ');
  const total = summarizeCenterRows(report?.students ?? []);
  const change = (key: keyof Filters, value: string) => setDraft(s => ({ ...s, [key]: value, ...(key !== 'classId' && key !== 'from' && key !== 'until' ? {classId: ''} : {}) }));
  const snapshot = report ? new Date(report.generatedAt).toLocaleString('vi-VN') : '';
  const pageSize = 10;
  const pageOf = <T,>(rows: T[], requested: number, label: string, select: (page: number) => void) => {
    const pages = Math.ceil(rows.length / pageSize);
    const page = Math.max(1, Math.min(requested, pages));
    return {
      rows: printing ? rows : rows.slice((page - 1) * pageSize, page * pageSize),
      controls: !printing && pages > 1 && <nav aria-label={label} className="mt-3 flex flex-wrap items-center justify-end gap-3 text-sm">
        <span aria-live="polite">Trang {page} / {pages} · {rows.length} dòng</span>
        <button className="cm-secondary-button" disabled={page === 1} onClick={() => select(page - 1)}>Trước</button>
        <button className="cm-secondary-button" disabled={page === pages} onClick={() => select(page + 1)}>Sau</button>
      </nav>
    };
  };
  const classTable = pageOf(report?.classes ?? [], classPage, 'Phân trang so sánh các lớp', setClassPage);
  const studentTable = pageOf(report?.students ?? [], studentPage, 'Phân trang học sinh theo lớp', setStudentPage);
  const content = report && <>
    <div className="cr-scope"><b>Phạm vi báo cáo</b><span>{scope}</span></div>
    <div className="cr-metrics">{[
      ['Tỷ lệ nộp bài', total.completionRate == null ? '—' : score(total.completionRate, '%'), `${total.submitted} / ${total.assigned} lượt được giao`],
      ['Điểm TB đã chốt', total.averageScore == null ? '—' : score(total.averageScore), total.finalCount ? 'Trên thang điểm 10' : 'Chưa có điểm đã chốt'],
      ['Lớp trong phạm vi', report.classes.length, 'Theo bộ lọc hiện tại'],
      ['Học sinh', total.students, 'Không đếm trùng giữa các lớp'],
      ['Lượt có điểm chốt', total.finalCount, 'Mỗi học sinh × một bài tập'],
      ['Học sinh cần hỗ trợ', total.supportCount, 'Xem tiêu chí ở cuối báo cáo']
    ].map(([label, value, detail]) => <div className="cr-metric" key={label}><span>{label}</span><strong>{value}</strong><small>{detail}</small></div>)}</div>
    <h2 className="cr-section"><span>01</span> So sánh các lớp</h2>
    <div className="overflow-x-auto"><table className="center-report-table"><thead><tr>{['Lớp / Môn', 'Sĩ số hiện tại', 'Số bài', 'Được giao', 'Đã nộp', 'Tỷ lệ', 'Quá hạn', 'Điểm đã chốt'].map(h => <th key={h}>{h}</th>)}</tr></thead><tbody>{classTable.rows.map(c => {
      const s = summarizeCenterRows(report.students.filter(r => r.classId === c.classId));
      return <tr key={c.classId}><td><Link className="underline" to={`/quan-ly/lop-hoc/${c.classId}/tong-quan`}>{c.className}</Link><p className="text-xs">{c.subjectName} · {c.academicYear} · {c.status === 'Active' ? 'Hoạt động' : 'Lưu trữ'}</p></td><td>{c.studentCount}</td><td>{c.assignmentCount}</td><td>{s.assigned}</td><td>{s.submitted}</td><td>{score(s.completionRate, '%')}</td><td>{s.overdue}</td><td>{score(s.averageScore)}<p className="text-xs">{s.finalCount} lượt đã chốt</p></td></tr>;
    })}</tbody></table></div>
    {classTable.controls}
    <h2 className="cr-section"><span>02</span> Học sinh theo lớp</h2>
    <div className="overflow-x-auto"><table className="center-report-table"><thead><tr>{['Học sinh', 'Lớp', 'Được giao', 'Đã nộp', 'Quá hạn', 'Điểm TB đã chốt', 'Theo dõi'].map(h => <th key={h}>{h}</th>)}</tr></thead><tbody>{studentTable.rows.map(r => <tr key={`${r.classId}-${r.studentId}`}><td>{r.fullName}<p className="text-xs">@{r.username}</p></td><td>{report.classes.find(c => c.classId === r.classId)?.className}</td><td>{r.assigned}</td><td>{r.submitted}</td><td>{r.overdue}</td><td>{score(r.averageScore)}</td><td>{r.needsSupport ? 'Cần hỗ trợ' : r.finalCount ? 'Chưa phát hiện nguy cơ' : 'Chưa đủ dữ liệu đánh giá'}</td></tr>)}</tbody></table></div>
    {studentTable.controls}
    {report.classes.length === 0 && <p>Không có lớp phù hợp với bộ lọc.</p>}
    <details className="cr-notes" open={printing}><summary className="font-semibold cursor-pointer">Cách tính và giới hạn dữ liệu</summary><ul className="list-disc pl-5 text-sm space-y-2 mt-3">{centerReportNotes.map(n => <li key={n}>{n}</li>)}</ul></details>
  </>;
  return <div className="cr-dashboard">
    <header className="cr-hero"><div><small>EDUTWIN / QUẢN LÝ TRUNG TÂM</small><h1>Thống kê &amp; Báo cáo</h1><p>{report?.centerName}{report && ' · Dữ liệu lúc ' + snapshot}</p></div>
    {report && !query.isError && <div className="cr-actions"><button className="cm-primary-button" disabled={busy || query.isFetching} onClick={async () => {setBusy(true);setError('');try{const XLSX=await import('xlsx');XLSX.writeFile(await buildCenterReportWorkbook(report,scope),`EduTwin_Bao_cao_trung_tam_${report.generatedAt.slice(0,10)}.xlsx`,{compression:true});}catch{setError('Không thể xuất Excel. Hãy thử lại.');}finally{setBusy(false);}}}>{busy ? 'Đang xuất…' : 'Xuất Excel (.xlsx)'}</button><button className="cm-secondary-button" disabled={query.isFetching} onClick={() => setPrinting(true)}>In / Lưu PDF</button></div>}
    </header>
    <form className="cm-surface p-4 grid gap-3 sm:grid-cols-3" onSubmit={e => {e.preventDefault(); if(draft.from && draft.until && draft.from > draft.until) {setError('Ngày bắt đầu không được sau ngày kết thúc.'); return;} setError(''); applyFilters({...draft});}}>
      <h2 className="cr-filter-title">Bộ lọc báo cáo</h2>
      <label>Năm học<select className="cm-field w-full" value={draft.academicYear} onChange={e => change('academicYear',e.target.value)}><option value="">Tất cả năm học</option>{[...new Set(classes.map(c => c.academicYear))].sort().map(y => <option key={y}>{y}</option>)}</select></label>
      <label>Môn học<select className="cm-field w-full" value={draft.subjectId} onChange={e => change('subjectId',e.target.value)}><option value="">Tất cả môn</option>{subjects.map(([id,name]) => <option key={id} value={id}>{name}</option>)}</select></label>
      <label>Khối<select className="cm-field w-full" value={draft.gradeLevel} onChange={e => change('gradeLevel',e.target.value)}><option value="">Tất cả khối</option>{[10,11,12].map(g => <option key={g} value={g}>Khối {g}</option>)}</select></label>
      <label>Lớp<select className="cm-field w-full" value={draft.classId} onChange={e => change('classId',e.target.value)}><option value="">Tất cả lớp</option>{classes.filter(c => (!draft.academicYear || c.academicYear === draft.academicYear) && (!draft.subjectId || c.subjectId === draft.subjectId) && (!draft.gradeLevel || String(c.gradeLevel) === draft.gradeLevel)).map(c => <option key={c.classId} value={c.classId}>{c.className}</option>)}</select></label>
      <label>Từ ngày (UTC)<input className="cm-field w-full" type="date" value={draft.from} onChange={e => change('from', e.target.value)} /></label>
      <label>Đến ngày (UTC)<input className="cm-field w-full" type="date" value={draft.until} onChange={e => change('until', e.target.value)} /></label>
      <div className="cr-filter-actions"><button className="cm-primary-button" disabled={query.isFetching}>Áp dụng bộ lọc</button><button type="button" className="cm-secondary-button" onClick={() => {setDraft(empty);applyFilters(empty);setError('');}}>Đặt lại</button><button type="button" className="cm-secondary-button" disabled={query.isFetching} onClick={() => {void query.refetch();void catalog.refetch();}}>Làm mới</button></div>
    </form>
    {error && <p role="alert">{error}</p>}
    {catalog.isError && <p role="alert">Không tải được danh mục bộ lọc. Hãy bấm Làm mới.</p>}
    {query.isPending && <p role="status">Đang tổng hợp báo cáo từ dữ liệu thực…</p>}
    {query.isError && <SafeErrorPanel error={query.error} fallback={`Không tải được báo cáo cho phạm vi: ${scope}. Bộ lọc vẫn được giữ nguyên. Bấm “Thử lại” để tải lại báo cáo.`} onRetry={() => void query.refetch()} />}
    {report && !query.isError && content}
    {printing && report && createPortal(<div ref={printRef} role="dialog" aria-modal="true" aria-label="Bản in báo cáo trung tâm" tabIndex={-1} className="center-report-overlay"><div className="center-report-print-controls"><button onClick={() => window.print()}>In / Lưu PDF</button><button onClick={() => setPrinting(false)}>Đóng bản in</button><p>Chọn “Lưu dưới dạng PDF”. Bản in giữ đúng bộ lọc đã áp dụng và không gồm sidebar.</p></div><article className="center-report-paper" data-center-academic-print><header className="cr-letterhead"><small>EDUTWIN &nbsp; / &nbsp; BÁO CÁO HỌC TẬP</small><h1>Báo cáo kết quả học tập</h1><p>{report.centerName} · Dữ liệu lúc {snapshot}</p></header>{content}</article></div>,document.body)}
  </div>;
}
