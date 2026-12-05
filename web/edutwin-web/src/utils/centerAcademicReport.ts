export interface CenterReportClass {
  classId: string; className: string; subjectId: string; subjectName: string;
  academicYear: string; gradeLevel: number | null; status: string; studentCount: number; assignmentCount: number;
}
export interface CenterReportStudent {
  classId: string; studentId: string; fullName: string; username: string;
  assigned: number; submitted: number; overdue: number; finalCount: number;
  finalScoreTotal: number; averageScore: number | null; needsSupport: boolean;
}
export interface CenterAcademicReport {
  centerName: string; generatedAt: string; classes: CenterReportClass[]; students: CenterReportStudent[];
}
export function summarizeCenterRows(rows: CenterReportStudent[]) {
  const assigned = rows.reduce((n, r) => n + r.assigned, 0);
  const submitted = rows.reduce((n, r) => n + r.submitted, 0);
  const finalCount = rows.reduce((n, r) => n + r.finalCount, 0);
  const score = rows.reduce((n, r) => n + r.finalScoreTotal, 0);
  return { students: new Set(rows.map(r => r.studentId)).size, assigned, submitted,
    overdue: rows.reduce((n, r) => n + r.overdue, 0), finalCount,
    completionRate: assigned ? submitted * 100 / assigned : null,
    averageScore: finalCount ? score / finalCount : null,
    supportCount: new Set(rows.filter(r => r.needsSupport).map(r => r.studentId)).size };
}
export const centerReportNotes = [
  'Điểm trung bình: cộng điểm thang 10 của các lượt đã được giáo viên chốt và có điểm, rồi chia cho số lượt đó. Điểm 0 vẫn tính; nếu chưa có điểm chốt thì không tính trung bình.',
  'Tỷ lệ nộp: số lượt đã hoàn thành chia cho số lượt được giao. Một học sinh nhận một bài tính là một lượt. Không tính bài nháp; chưa giao bài thì chưa có tỷ lệ.',
  'Cần hỗ trợ: trong phạm vi lọc, học sinh có bài chưa hoàn thành đã qua hạn nộp, hoặc có điểm trung bình đã chốt của ít nhất một lớp dưới 5 (sau khi làm tròn đến hai chữ số). Đây là quy tắc theo dõi, không phải dự đoán.',
  'Sĩ số lớp chỉ tính ghi danh đang hoạt động. Bảng chi tiết còn giữ học sinh đã rút lớp nếu có lượt giao trong phạm vi lọc và hồ sơ, tài khoản chưa bị xóa. Tổng số học sinh đếm mỗi người một lần.',
  'Bộ lọc ngày áp dụng cho bài tập, không phải ngày nộp hay ngày ghi danh. Ưu tiên ngày thi, sau đó hạn nộp, cuối cùng là ngày xuất bản. Tính trọn ngày theo UTC; khi lọc ngày, bài thiếu cả ba mốc bị loại.',
  'Chỉ tổng hợp trung tâm của phiên đăng nhập. Báo cáo không trả lời giải, ảnh nháp hay nhận xét riêng và không dùng mức thành thạo để tính điểm.'
];
export async function buildCenterReportWorkbook(report: CenterAcademicReport, scope: string) {
  const XLSX = await import('xlsx');
  const book = XLSX.utils.book_new();
  const add = (name: string, rows: (string | number | null)[][]) => {
    const sheet = XLSX.utils.aoa_to_sheet(rows);
    sheet['!cols'] = Array.from({ length: Math.max(...rows.map(r => r.length)) }, (_, i) => ({ wch: i < 2 ? 36 : 22 }));
    XLSX.utils.book_append_sheet(book, sheet, name);
  };
  const total = summarizeCenterRows(report.students);
  add('Tong_quan', [['THỐNG KÊ & BÁO CÁO TRUNG TÂM'], ['Trung tâm', report.centerName], ['Phạm vi', scope], ['Dữ liệu lúc (UTC)', report.generatedAt],
    ['Số lớp', report.classes.length], ['Học sinh không trùng', total.students], ['Lượt được giao', total.assigned], ['Lượt đã nộp', total.submitted],
    ['Tỷ lệ nộp (%)', total.completionRate], ['Điểm TB đã chốt /10', total.averageScore], ['Lượt đã chốt', total.finalCount], ['Học sinh cần hỗ trợ', total.supportCount], [], ...centerReportNotes.map(n => [n])]);
  add('So_sanh_lop', [['Lớp', 'Môn', 'Năm học', 'Khối', 'Trạng thái', 'Sĩ số hiện tại', 'Số bài', 'Lượt giao', 'Đã nộp', 'Tỷ lệ (%)', 'Quá hạn', 'Lượt đã chốt', 'Điểm TB /10'],
    ...report.classes.map(c => { const s = summarizeCenterRows(report.students.filter(r => r.classId === c.classId)); return [c.className, c.subjectName, c.academicYear, c.gradeLevel, c.status, c.studentCount, c.assignmentCount, s.assigned, s.submitted, s.completionRate, s.overdue, s.finalCount, s.averageScore]; })]);
  add('Hoc_sinh_theo_lop', [['Học sinh', 'Tên đăng nhập', 'Lớp', 'Được giao', 'Đã nộp', 'Quá hạn', 'Lượt đã chốt', 'Điểm TB /10', 'Cần hỗ trợ'],
    ...report.students.map(r => [r.fullName, r.username, report.classes.find(c => c.classId === r.classId)?.className ?? '', r.assigned, r.submitted, r.overdue, r.finalCount, r.averageScore, r.needsSupport ? 'Có' : 'Chưa phát hiện'])]);
  // aoa_to_sheet stores strings as text cells, never as formulas.
  return book;
}
