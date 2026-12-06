import { Fragment, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { httpClient } from "../api/httpClient";
import { useAuthStore } from "../stores/authStore";
import { SafeErrorPanel, Skeleton } from "../components/centerManager";
import { ClassHistoryPanel } from "../components/ClassHistoryPanel";
import type { ClassDto, StudentDto } from "../types/organization";
import { assessmentLabel, reportScoreText, type StudentAcademicSummary } from "./teacher/teacherReportsHelpers";

interface ClassReport {
  class: ClassDto;
  generatedAt: string;
  totalAssignments: number;
  students: { student: StudentDto; summary: StudentAcademicSummary }[];
}

/** Governance report only: never mounts teacher authoring/grading controls. */
export function CenterClassReportPage() {
  const [expanded, setExpanded] = useState<string | null>(null);
  const { classId } = useParams<{ classId: string }>();
  const actor = useAuthStore(state => state.user);
  const query = useQuery({
    queryKey: ["class-academic-report", actor?.centerId, actor?.userId, classId],
    queryFn: async () => (await httpClient.get<{ data: ClassReport }>(`/classes/${classId}/academic-report`)).data.data,
    enabled: Boolean(classId && actor?.accountType === "CenterManager"),
  });
  if (query.isPending) return <div className="p-4 sm:p-6 lg:p-8"><Skeleton className="h-80 w-full" /></div>;
  if (query.isError) return <div className="p-4 sm:p-6 lg:p-8"><SafeErrorPanel error={query.error} onRetry={() => void query.refetch()} /></div>;
  const report = query.data;
  if (!report) return null;
  const submitted = report.students.reduce((sum, r) => sum + r.summary.completedCount, 0);
  const overdue = report.students.reduce((sum, r) => sum + r.summary.overdueCount, 0);
  const metrics = [["Học sinh trong báo cáo", report.students.length], ["Bài tập của lớp", report.totalAssignments], ["Lượt đã nộp", submitted], ["Lượt quá hạn", overdue]] as const;
  return <main className="mx-auto w-full min-w-0 max-w-[90rem] space-y-5 p-4 sm:p-6 lg:p-8" data-testid="center-class-report-readonly">
    <Link to="/quan-ly/lop-hoc" className="text-sm font-semibold text-indigo-700 hover:underline dark:text-indigo-300">← Danh sách lớp</Link>
    <header className="rounded-2xl bg-slate-900 px-6 py-6 text-white">
      <p className="text-xs font-semibold uppercase tracking-widest text-cyan-300">Báo cáo lớp</p>
      <h1 className="mt-2 text-3xl font-bold">{report.class.className}</h1>
      <p className="mt-2 text-sm text-slate-200">{report.class.subject.subjectName} · {report.class.academicYear} · {report.class.status === "Archived" ? "Đã lưu trữ — chỉ xem" : "Đang hoạt động"}</p>
    </header>
    <dl className="grid grid-cols-2 gap-3 lg:grid-cols-4">{metrics.map(([label,value]) =>
      <div key={label} className="cm-surface p-4"><dt className="text-sm text-[var(--cm-text-secondary)]">{label}</dt><dd className="mt-1 text-2xl font-bold tabular-nums">{value}</dd></div>
    )}</dl>
    <section className="cm-surface overflow-hidden">
      <header className="p-5"><h2 className="text-lg font-bold">Tiến độ từng học sinh</h2>
        <p className="mt-1 text-sm text-[var(--cm-text-secondary)]">Chọn tên học sinh để xem bài làm. Điểm trung bình chỉ tính kết quả đã chốt, theo thang 10.</p></header>
      <div className="overflow-x-auto"><table className="w-full min-w-[46rem] text-left text-sm tabular-nums">
        <thead className="bg-[var(--cm-surface-muted)] text-[var(--cm-text-secondary)]"><tr>{["Học sinh", "Bài đã giao", "Đã nộp", "Quá hạn", "Điểm TB đã chốt", "Đánh giá"].map(label => <th scope="col" key={label} className="whitespace-nowrap px-4 py-3">{label}</th>)}</tr></thead>
        <tbody>{report.students.map(({ student, summary }) => {
          const open = expanded === student.studentId;
          return <Fragment key={student.studentId}><tr className="border-t border-[var(--cm-border)]">
            <th scope="row" className="p-4"><button type="button" aria-expanded={open} onClick={() => setExpanded(open ? null : student.studentId)} className="text-left font-semibold hover:underline"><span aria-hidden="true">{open ? "▾" : "▸"} </span>{student.fullName}</button></th>
            <td className="p-4">{summary.totalAssigned}</td><td className="p-4">{summary.completedCount}</td><td className="p-4">{summary.overdueCount}</td>
            <td className="p-4">{summary.averageScore == null ? "Chưa có" : summary.averageScore.toFixed(1) + " / 10"}</td><td className="p-4">{assessmentLabel(summary)}</td></tr>
            {open && <tr><td colSpan={6} className="bg-[var(--cm-surface-muted)] p-5"><h3 className="mb-2 font-semibold">Bài làm của {student.fullName}</h3>
              {summary.records.length ? <ul className="divide-y divide-[var(--cm-border)]">{summary.records.map(r => <li key={r.assignmentId} className="flex flex-wrap justify-between gap-2 py-2"><strong>{r.title}</strong><span>{r.completedQuestionCount}/{r.totalQuestionCount} câu · {reportScoreText(r)}</span></li>)}</ul> : <p>Chưa được giao bài tập.</p>}</td></tr>}</Fragment>;
        })}</tbody>
      </table></div>
      {!report.students.length && <p className="p-5">Chưa có học sinh hoặc bài làm trong phạm vi báo cáo.</p>}
    </section>
    <ClassHistoryPanel classId={classId!} />
  </main>;
}
