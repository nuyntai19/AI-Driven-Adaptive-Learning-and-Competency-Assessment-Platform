import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { startLearningMission, abandonMissionRun, getMissionRun, getActivityAiFeedback, saveActivityDraft, requestActivityAssistance, submitActivity, evaluateMissionRunV4 } from "../../api/learningPathApi";
import { useAuthStore } from "../../stores/authStore";
import { ScratchpadInlinePanel, type ScratchpadInlinePanelHandle } from "../math/ScratchpadInlinePanel";
import { transcribeHandwriting } from "../../api/handwritingApi";
import { prepareAttemptAttachmentUpload } from "../../api/learningFeedbackApi";
import { getActivityAttachment } from "../../api/learningPathApi";
import { readScratchpadPhoto } from "../../utils/scratchpadPngImport";
import { deriveFinalAnswer } from "../../utils/finalAnswer";
import { answerReasoningPlaceholder, answerWorkPlaceholder, usesMathInput } from "../../utils/answerPlaceholders";
import { useModalAccessibility } from "../../utils/useModalAccessibility";
import { useStudentSubjects } from "../../utils/useStudentSubjects";
import { WorkToolbar } from "../learning/WorkToolbar";
import { BookmarkButton } from "../learning/BookmarkButton";
import { GradedAnswerPreview } from "../learning/GradedAnswerPreview";
import { SideAssistantWorkspace, type AssistantToolTab } from "../math/SideAssistantWorkspace";
import { QuestionImage } from "../QuestionImage";
import { RichMathText } from "../math/RichMathText";
import { useWorkInputMode } from "../../hooks/useWorkInputMode";
import { WorkTextBox } from "../learning/WorkTextBox";
import type { ActivityRunDto, AgendaItemDto, MissionRunDto, ActivitySubmissionResponseDto, QuestionLearningFeedbackDto, AssistanceResponseDto, V4SessionEvaluationResultDto } from "../../types/learningPath";
import { extractProblemDetails } from "../../utils/problemDetails";
import { ongoingMissionFromError } from "../../utils/learningMission";

const outcomeNames: Record<string, string> = { Passed: "Đạt yêu cầu kiểm tra độc lập", NotPassed: "Cần củng cố thêm", NeedsSupport: "Cần củng cố thêm",
  ActivityOnlyCompleted: "Đã hoàn thành hoạt động học", InsufficientEvidence: "Chưa đủ bằng chứng", Inconclusive: "Chưa kết luận · sẽ kiểm tra bổ sung",
  PendingGrading: "Đang chờ chấm bài", TimedOut: "Đã hết giờ · giữ nguyên câu đã nộp" };
const activityNames: Record<string, string> = { Study: "Tìm hiểu và ví dụ", WorkedExample: "Ví dụ từng bước", FindError: "Tìm và sửa lỗi",
  Explore: "Khám phá", Practice: "Luyện có hướng dẫn", IndependentCheck: "Tự kiểm tra", Explain: "Giải thích", CompleteSolution: "Hoàn thiện lời giải" };
function activityDraft(a: ActivityRunDto): Record<string, unknown> {
  try { return JSON.parse(a.draftPayload ?? "{}") ?? {}; } catch { return {}; }
}

const deferred = (a: ActivityRunDto) => activityDraft(a).deferred === true;
const answered = (a: ActivityRunDto) => activityDraft(a).readyToSubmit === true;
const done = (a: ActivityRunDto) => a.status === "Submitted" || a.status === "Completed";

export function MissionPlayerModal({ isOpen, onClose, onResumeMission, mission, subjectId, contextLabel, nextLabel }: { isOpen: boolean; onClose: () => void; onResumeMission: (mission: AgendaItemDto) => void; mission: AgendaItemDto | null; subjectId: string; contextLabel?: string; nextLabel?: string }) {
  const cache = useQueryClient();
  const actor = useAuthStore(s => s.user);
  const [feedbackActivity, setFeedbackActivity] = useState<ActivityRunDto | null>(null);
  const reviewing = !mission?.retry && !!mission?.latestRunId && (mission.reviewOnly || mission.status === "Completed");
  const key = ["mission-run", actor?.centerId, actor?.userId, subjectId, mission?.missionId, reviewing, reviewing ? mission?.latestRunId : null, !!mission?.retry, mission?.questionCount ?? null];
  const run = useQuery({ queryKey: key, queryFn: () => reviewing ? getMissionRun(mission!.missionId, mission!.latestRunId!)
    : startLearningMission(mission!.missionId, { retry: mission!.retry, questionCount: mission!.questionCount || undefined }), enabled: isOpen && !!mission,
    staleTime: Infinity, retry: false, refetchOnWindowFocus: false });
  const [wallClock, setWallClock] = useState(Date.now);
  const remainingSeconds = run.data?.expiresAt ? Math.max(0, Math.ceil((new Date(run.data.expiresAt).getTime() - wallClock) / 1000)) : null;
  const expired = remainingSeconds === 0;
  useEffect(() => {
    if (!run.data?.expiresAt || reviewing) return;
    const timer = setInterval(() => setWallClock(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [run.data?.expiresAt, reviewing]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [confirmFinish, setConfirmFinish] = useState(false);
  const manualFinish = run.data?.requiresSubmissionConfirmation === true;
  const activities = run.data?.activities ?? [];
  const pending = activities.filter(a => !done(a));
  const current = reviewing || expired || confirmFinish ? undefined : pending.find(a => a.activityRunId === selectedId)
    ?? pending.find(a => !manualFinish || (!deferred(a) && !answered(a)));
  const reviewBeforeFinish = manualFinish && !expired && run.data?.status === "InProgress";
  const draftGuard = useRef<(() => Promise<boolean>) | null>(null);
  const selectActivity = async (id: number | null, showConfirmation = false) => {
    if (draftGuard.current && !await draftGuard.current()) return;
    setSelectedId(id);
    setConfirmFinish(showConfirmation);
  };
  const updateActivity = (id: number, update: Partial<ActivityRunDto>) =>
    cache.setQueryData<MissionRunDto>(key, old => old ? {
      ...old, activities: old.activities.map(a => a.activityRunId === id ? { ...a, ...update } : a),
    } : old);
  const finish = useMutation({
    mutationFn: async () => {
      const incomplete = pending.find(a => {
        const draft = activityDraft(a);
        return draft.finalAnswer && a.question?.question.reasoningRequired && a.question.question.options?.length && !(typeof draft.reasoningText === "string" && draft.reasoningText.trim());
      });
      if (incomplete) throw new Error(`Câu ${incomplete.activityOrder}: hãy bổ sung giải thích bắt buộc trước khi nộp.`);
      for (const a of pending) {
        const draft = activityDraft(a);
        const hasAnswer = typeof draft.finalAnswer === "string" && !!draft.finalAnswer.trim();
        const res = await submitActivity(a.activityRunId, {
          clientSubmissionId: typeof draft.clientSubmissionId === "string" ? draft.clientSubmissionId : crypto.randomUUID(), questionId: a.question?.question.questionId,
          skipped: !hasAnswer, finalAnswer: hasAnswer ? String(draft.finalAnswer) : "SKIPPED",
          reasoningText: typeof draft.reasoningText === "string" ? draft.reasoningText : undefined,
          drawingUploadToken: hasAnswer && typeof draft.drawingUploadToken === "string" ? draft.drawingUploadToken : undefined,
          timeSpentSeconds: typeof draft.timeSpentSeconds === "number" ? draft.timeSpentSeconds : 0,
        });
        updateActivity(a.activityRunId, { status: res.activityStatus, submittedResponse: hasAnswer ? String(draft.finalAnswer) : "Đã bỏ qua câu này" });
      }
      return evaluateMissionRunV4(run.data!.sessionRunId, true);
    },
    onError: () => { void run.refetch(); },
    onSuccess: result => {
      if (result.outcome === "InsufficientEvidence") {
        void run.refetch();
        setConfirmFinish(false);
        return;
      }
      cache.setQueryData(["mission-evaluation", actor?.centerId, actor?.userId, run.data?.sessionRunId], result);
      cache.setQueryData<MissionRunDto>(key, old => old ? {
        ...old, status: result.outcome === "PendingGrading" ? "Grading" : "Completed",
      } : old);
      setConfirmFinish(false);
      void run.refetch();
    },
  });
  const evaluation = useQuery({ queryKey: ["mission-evaluation", actor?.centerId, actor?.userId, run.data?.sessionRunId],
    queryFn: () => evaluateMissionRunV4(run.data!.sessionRunId), enabled: isOpen && !reviewBeforeFinish && !!run.data && (!reviewing || run.data.status === "Completed") && !current && !feedbackActivity && run.data.activities.length > 0 && (run.data.activities.every(done) || expired),
    retry: false, staleTime: Infinity, refetchInterval: query => query.state.data?.outcome === "PendingGrading" || query.state.data?.aiGradingInProgress || (query.state.data?.aiReasoningReview?.pendingAnswers ?? 0) > 0 ? 3000 : false, refetchIntervalInBackground: true });
  // Drop the cached run on close: reopening must read the server state (saved draft, hints, a cancelled or finished run).
  const close = () => {
    cache.removeQueries({ queryKey: ["mission-run"] });
    for (const name of ["learning-agenda", "learning-paths", "studentTwin", "studentTwinHistory", "studentDashboard", "student-workspace-summary"])
      void cache.invalidateQueries({ queryKey: [name] });
    onClose();
  };
  const requestClose = () => { void (async () => { if (!draftGuard.current || await draftGuard.current()) close(); })(); };
  const [paused, setPaused] = useState(false);
  const [confirmCancel, setConfirmCancel] = useState(false);
  // Stays open from one question to the next, like the assignment player.
  const [activeTool, setActiveTool] = useState<AssistantToolTab | null>(null);
  const [activeSeconds, setActiveSeconds] = useState(0);
  const runActive = !reviewing && run.data?.status === "InProgress";
  // The clock only counts active study time; it stops while paused or between sets.
  useEffect(() => {
    if (paused || !runActive || !current) return;
    const timer = setInterval(() => setActiveSeconds(v => v + 1), 1000);
    return () => clearInterval(timer);
  }, [paused, runActive, current]);
  const dialogRef = useRef<HTMLElement>(null);
  useModalAccessibility({ isOpen: isOpen && !!mission, onClose: requestClose, containerRef: dialogRef });
  const abandon = useMutation({ mutationFn: () => abandonMissionRun(mission!.missionId, run.data!.sessionRunId), onSuccess: () => close() });
  const submittedCount = activities.filter(done).length;
  const feedbackDraft = feedbackActivity ? activityDraft(feedbackActivity) : {};
  const independentRun = !!run.data?.activities.some(a => a.activityType === "IndependentCheck" || a.activityType === "TransferChallenge");
  const cancelBlocked = independentRun && submittedCount > 0;
  if (!isOpen || !mission) return null;
  const ongoing = ongoingMissionFromError(run.error, mission);
  return <div className="fixed inset-0 z-50 bg-white dark:bg-slate-900">
    <section ref={dialogRef} tabIndex={-1} role="dialog" aria-modal="true" aria-labelledby="mission-title" className="flex h-full w-full flex-col overflow-hidden bg-white text-slate-900 dark:bg-slate-900 dark:text-slate-100">
      <header className="z-10 flex shrink-0 items-start justify-between gap-4 border-b border-slate-200 bg-white p-5 dark:border-slate-700 dark:bg-slate-900">
        <div>{contextLabel && <p className="mb-1 text-xs font-medium text-slate-500">{contextLabel}</p>}<p className="text-xs font-semibold uppercase tracking-wider text-indigo-600">{mission.skillName}</p><h2 id="mission-title" className="mt-1 text-xl font-semibold">{mission.title}</h2>
          {mission.remediationOriginLabel && <p className="mt-1 text-xs text-amber-700 dark:text-amber-300">{mission.remediationOriginLabel}</p>}
          {!!mission.remediationRound && mission.purpose === "Practice" && <p className="mt-1 text-sm text-slate-500">Làm bài tập tập trung vào {mission.remediationFocuses?.join(" + ") ?? mission.skillName}.</p>}
          {run.data && <p className="mt-2 text-xs text-slate-500">{run.data.activities.filter(a => (done(a) || answered(a)) && a.submittedResponse !== "Đã bỏ qua câu này" && activityDraft(a).skipped !== true).length}/{run.data.activities.length} hoạt động đã lưu · Tiến độ lưu theo tài khoản</p>}</div>
        <div className="flex shrink-0 items-center gap-2">
          {runActive && <span className="font-mono text-sm tabular-nums text-slate-500" title={remainingSeconds != null ? "Thời gian làm bài còn lại" : "Thời gian học thực tế (không tính lúc tạm dừng)"}>{clock(remainingSeconds ?? activeSeconds)}</span>}
          {runActive && !paused && remainingSeconds == null && <button className="rounded-lg border px-3 py-1 text-sm" onClick={() => { setPaused(true); setConfirmCancel(false); }}>Tạm dừng</button>}
          <button className="rounded-lg border px-3 py-1" aria-label="Đóng và giữ tiến độ" title="Đóng · tiến độ và bản nháp được giữ" disabled={finish.isPending} onClick={requestClose}>×</button>
        </div>
      </header>
      <div className="min-h-0 w-full flex-1 overflow-y-auto">
      <div className={`mx-auto w-full space-y-5 p-5 sm:p-7 ${current?.question && !feedbackActivity && !paused ? "max-w-[1700px]" : "max-w-5xl"}`}>
        {remainingSeconds != null && !reviewing && <p className="rounded-xl border border-amber-200 bg-amber-50 p-3 text-sm text-amber-950">Bài bấm giờ: đồng hồ tiếp tục chạy khi đóng cửa sổ. Hết giờ sẽ giữ các câu đã nộp và kết thúc lượt.</p>}
        {reviewing && <p className="rounded-xl bg-slate-50 p-3 text-sm text-slate-600">Đang xem lại lượt học đã lưu. Không tạo lượt làm mới.</p>}
        {run.isPending && <p role="status">Đang mở nhiệm vụ và khôi phục tiến độ…</p>}
        {run.error && <div role="alert" className="rounded-xl bg-rose-50 p-4 text-rose-800">
          <p>{ongoing ? `Bạn đang học dở “${ongoing.title}” trong môn này. Tiếp tục buổi đó trước khi mở buổi mới; tiến độ của bạn vẫn được giữ.` : extractProblemDetails(run.error).message}</p>
          {ongoing ? <button className="mt-3 rounded-lg bg-indigo-600 px-4 py-2 font-semibold text-white" onClick={() => onResumeMission(ongoing)}>Tiếp tục: {ongoing.title}</button>
            : <div className="mt-3 flex flex-wrap gap-4">
              {/* A 409 is a state the student cannot change by asking again. */}
              {(run.error as { response?: { status?: number } }).response?.status !== 409 && <button className="underline" onClick={() => void run.refetch()}>Thử lại</button>}
              <button className="underline" onClick={close}>Về lộ trình</button>
            </div>}</div>}
        {run.data && <div><div className="h-2 overflow-hidden rounded-full bg-slate-100"><div className="h-full rounded-full bg-indigo-600 transition-all" style={{ width: `${100 * run.data.activities.filter(a => done(a) || answered(a)).length / Math.max(1, run.data.activities.length)}%` }} /></div>
          {!reviewing && !!mission.questionCount && (mission.purpose === "Practice" || mission.purpose === "Review") && run.data.activities.length !== mission.questionCount &&
            <p className="mt-2 text-xs text-slate-500">Bộ này đã mở trước đó với {run.data.activities.length} câu nên giữ nguyên để kết quả so sánh được. Thời gian mới áp dụng từ bộ tiếp theo.</p>}
          <div aria-label="Các câu trong buổi" className="mt-3 flex flex-wrap gap-2">{activities.map(a => {
            const editable = reviewBeforeFinish && !done(a);
            const status = done(a) ? "Đã nộp" : answered(a) ? "Đã lưu · có thể sửa" : deferred(a) ? "Đã để sau" : "Chưa nộp";
            return <button key={a.activityRunId} type="button"
              disabled={paused || finish.isPending || (!editable && (!done(a) || (reviewBeforeFinish ? !a.question : !a.learningFeedback && !a.content)))}
              onClick={() => { if (editable) { setFeedbackActivity(null); void selectActivity(a.activityRunId); } else { void (async () => {
                if (!draftGuard.current || await draftGuard.current()) setFeedbackActivity(a);
              })(); } }}
              aria-current={current?.activityRunId === a.activityRunId ? "step" : undefined}
              className={`h-9 w-9 rounded-lg border text-sm ${done(a) || answered(a) ? "border-indigo-200 bg-indigo-50 text-indigo-700" : deferred(a) ? "border-amber-500 text-amber-700 dark:text-amber-300" : "border-slate-200"}`}
              aria-label={`Câu ${a.activityOrder}, ${status}`} title={status}>{a.activityOrder}</button>;
          })}</div></div>}
        {reviewBeforeFinish && !paused && !feedbackActivity && <>
          {!confirmFinish && <button type="button" className="rounded-xl border px-4 py-2 font-semibold" onClick={() => void selectActivity(null, true)}>
            Kiểm tra và nộp phần này
          </button>}
          {confirmFinish && <section className="space-y-3 rounded-xl border border-indigo-200 p-4" aria-label="Xác nhận nộp bài">
            <h3 className="font-semibold">Xác nhận nộp phần kiểm tra</h3>
            <p>{pending.some(a => !activityDraft(a).finalAnswer) ? `Câu chưa trả lời: ${pending.filter(a => !activityDraft(a).finalAnswer).map(a => a.activityOrder).join(", ")}. Em có thể quay lại làm tiếp hoặc nộp với các câu đó để trống.` : "Đã lưu đáp án. Em có thể chọn số câu để sửa trước khi xác nhận nộp cả phần."}</p>
            {finish.error && <p role="alert">{extractProblemDetails(finish.error).message}</p>}
            <div className="flex flex-wrap gap-3">
              {pending.length > 0 && <button type="button" disabled={finish.isPending} className="rounded-lg border px-4 py-2" onClick={() => void selectActivity(pending[0].activityRunId)}>Làm tiếp</button>}
              <button type="button" disabled={finish.isPending} className="rounded-lg bg-indigo-600 px-4 py-2 font-semibold text-white" onClick={() => finish.mutate()}>{finish.isPending ? "Đang nộp…" : "Nộp và hoàn thành"}</button>
            </div>
          </section>}
        </>}
        {paused && run.data && <div className="space-y-4 rounded-xl border border-slate-200 bg-slate-50 p-5 dark:border-slate-700 dark:bg-slate-800">
          <h3 className="text-lg font-semibold">Đang tạm dừng</h3>
          <p className="text-sm text-slate-600 dark:text-slate-300">Đã học {formatDuration(activeSeconds)} trong lượt này · {submittedCount}/{run.data.activities.length} hoạt động đã nộp. Bản nháp được lưu trên server; đồng hồ không chạy khi tạm dừng. Có thể thoát và quay lại sau, bài sẽ mở đúng chỗ đang làm.</p>
          <div className="flex flex-wrap gap-3">
            <button className="rounded-xl bg-indigo-600 px-5 py-3 font-semibold text-white" onClick={() => { setPaused(false); setConfirmCancel(false); }}>Tiếp tục học</button>
            <button className="rounded-xl border px-4 py-3" onClick={close}>Lưu và thoát</button>
            <button className="rounded-xl border border-rose-300 px-4 py-3 text-rose-700" onClick={() => setConfirmCancel(true)}>Hủy lượt này</button>
          </div>
          {confirmCancel && <div role="alertdialog" aria-label="Xác nhận hủy lượt" className="rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-900">
            {cancelBlocked ? <p>Bài tự kiểm tra đã có câu được nộp nên không hủy giữa chừng, để kết quả phản ánh đúng năng lực. Em có thể thoát và làm tiếp sau; tiến độ vẫn được giữ.</p>
              : <><p>Hủy lượt này? {submittedCount > 0 ? `${submittedCount} câu đã nộp vẫn được giữ trong lịch sử và hồ sơ năng lực; ` : ""}phần chưa nộp sẽ bị bỏ. Nhiệm vụ có thể bắt đầu lại bất cứ lúc nào{independentRun ? " với bộ câu mới" : ""}.</p>
                <div className="mt-3 flex flex-wrap gap-3"><button disabled={abandon.isPending} className="rounded-lg bg-rose-600 px-4 py-2 font-semibold text-white disabled:opacity-50" onClick={() => abandon.mutate()}>{abandon.isPending ? "Đang hủy…" : "Xác nhận hủy"}</button>
                  <button className="rounded-lg border border-rose-300 px-4 py-2" onClick={() => setConfirmCancel(false)}>Giữ lại</button></div></>}
            {abandon.error && <p className="mt-2">{extractProblemDetails(abandon.error).message}</p>}
          </div>}
        </div>}
        {feedbackActivity && !paused && <div className="space-y-4">{feedbackActivity.question && <RichMathText className="whitespace-pre-wrap text-base" text={feedbackActivity.question.question.questionText} />}
          {reviewBeforeFinish && feedbackActivity.question && <section className="space-y-2 rounded-xl border p-4">
            <h3 className="font-semibold">Câu trả lời đã nộp</h3>
            <RichMathText className="whitespace-pre-wrap" text={feedbackActivity.question.question.options
              ?.find(option => option.optionId === feedbackActivity.submittedResponse)?.text ?? feedbackActivity.submittedResponse ?? ""} />
            {typeof feedbackDraft.reasoningText === "string" && feedbackDraft.reasoningText &&
              <RichMathText className="whitespace-pre-wrap" text={feedbackDraft.reasoningText} />}
          </section>}
          {feedbackActivity.learningFeedback && <Feedback feedback={feedbackActivity.learningFeedback} />}
          <SubmittedActivityImage activity={feedbackActivity} />
          {feedbackActivity.content && <div className="rounded-xl border p-4"><h3 className="font-semibold">Cách hiểu em đã nộp</h3><p className="mt-2 whitespace-pre-wrap text-sm">{feedbackActivity.submittedResponse ?? "Chưa có nội dung để hiển thị."}</p></div>}
          {(feedbackActivity.learningFeedback || feedbackActivity.content) && <TutorFeedback activity={feedbackActivity} automatic />}
          <button className="rounded-xl bg-indigo-600 px-5 py-3 font-semibold text-white" onClick={() => setFeedbackActivity(null)}>{reviewBeforeFinish ? "Quay lại phần kiểm tra" : current ? "Câu tiếp theo" : "Xem tổng kết buổi học"}</button></div>}
        {current && !feedbackActivity && <div hidden={paused}><Activity subjectId={subjectId} key={current.activityRunId} activity={current} paused={paused} activeTool={activeTool} onActiveToolChange={setActiveTool}
          draftGuard={draftGuard}
          onDraftSaved={(draftPayload, draftRevision) => updateActivity(current.activityRunId, { draftPayload, draftRevision })}
          onDeferred={reviewBeforeFinish ? () => setSelectedId(null) : undefined}
          onSubmitted={(res, submittedResponse) => {
          const latest = cache.getQueryData<MissionRunDto>(key)?.activities.find(a => a.activityRunId === current.activityRunId) ?? current;
          const updated = { ...latest, status: res.activityStatus, learningFeedback: res.learningFeedback, submittedResponse };
          cache.setQueryData<MissionRunDto>(key, old => old ? { ...old, activities: old.activities.map(a => a.activityRunId === current.activityRunId ? updated : a) } : old);
          if (reviewBeforeFinish) setSelectedId(null);
          void run.refetch();
          if ((current.activityType === "Practice" && res.learningFeedback) || current.content) setFeedbackActivity(updated);
        }} /></div>}
        {reviewing && run.data && !feedbackActivity && <div className="rounded-xl bg-indigo-50 p-4 text-indigo-950"><h3 className="font-semibold">{outcomeNames[run.data.outcome] ?? "Bài làm đã lưu"}</h3><p className="mt-2 text-sm">Chọn số câu hoặc mở phần bên dưới để xem lại câu trả lời và lời giải đã lưu.</p></div>}
        {reviewing && !feedbackActivity && evaluation.data && <SetScores result={evaluation.data} />}
        {!reviewing && evaluation.isFetching && !evaluation.data && run.data && !current && !feedbackActivity && <p role="status">Đang tổng kết buổi học…</p>}
        {!reviewing && evaluation.error && <div role="alert" className="rounded-xl bg-rose-50 p-4 text-rose-800">Chưa lấy được kết quả. Bài đã nộp vẫn được giữ. {extractProblemDetails(evaluation.error).message}
          <button className="ml-2 underline" onClick={() => void evaluation.refetch()}>Đánh giá lại</button></div>}
        {!reviewing && evaluation.data && !feedbackActivity && (
          evaluation.data.outcome === "PendingGrading" ? (
            <div className="rounded-xl border border-amber-200 bg-amber-50 p-5 text-amber-950">
              <div className="flex items-center gap-3">
                <span className="inline-block h-5 w-5 animate-spin rounded-full border-2 border-amber-600 border-t-transparent" />
                <h3 className="text-lg font-semibold">Đang chấm điểm và phân tích lập luận bằng AI…</h3>
              </div>
              <p className="mt-2 text-sm leading-relaxed text-amber-900">
                Bài làm của bạn đã được ghi nhận an toàn. AI đang phân tích từng bước lập luận (thường mất 5-15 giây). Trang sẽ tự động hiển thị kết quả ngay khi chấm xong.
              </p>
              <div className="mt-4 flex flex-wrap items-center gap-3">
                <button
                  className="rounded-lg bg-amber-600 px-4 py-2 text-sm font-medium text-white hover:bg-amber-700"
                  onClick={() => void evaluation.refetch()}
                >
                  Kiểm tra kết quả ngay
                </button>
                <button className="rounded-lg border border-amber-300 px-4 py-2 text-sm text-amber-900 hover:bg-amber-100" onClick={close}>
                  Về tuyến học
                </button>
              </div>
            </div>
          ) : (
            <div className="rounded-xl border border-indigo-200 bg-indigo-50 p-5 text-indigo-950">
              <h3 className="text-xl font-semibold">{nextLabel ? "Đã xong phần kiểm tra này" : outcomeNames[evaluation.data.outcome] ?? evaluation.data.outcome}</h3>
              {evaluation.data.isProvisional && <p className="mt-2 inline-block rounded-full bg-amber-100 px-3 py-1 text-xs font-semibold text-amber-900">Tạm đạt · chờ giáo viên xác nhận</p>}
              <SetScores result={evaluation.data} />
              {evaluation.data.decisionReasons.map((r, i) => <p className="mt-3 text-sm leading-relaxed" key={i}>{r}</p>)}
              {evaluation.data.nextStep && <p className="mt-3 rounded-lg bg-white p-3 text-sm font-medium dark:bg-slate-900">Bước tiếp theo: {evaluation.data.nextStep}</p>}
              <p className="mt-4 text-sm">{nextLabel ? "Kết quả phần này được dùng để lập lộ trình. Nhận xét chi tiết có trong trang kết quả sau khi làm xong các phần." : "Quay lại tuyến học để xem bước tiếp theo và lịch ôn. Hoàn thành phần luyện chưa thay thế kết quả tự kiểm tra."}</p>
              <button className="mt-4 rounded-lg bg-indigo-600 px-4 py-2 text-white" onClick={close}>{nextLabel ?? "Về tuyến học"}</button>
            </div>
          )
        )}
        {!reviewBeforeFinish && !current && run.data?.activities.filter(a => a.content && done(a)).map(a => {
          const p = (a.content?.payload ?? {}) as Record<string, unknown>;
          return <details key={a.activityRunId} className="rounded-xl border border-slate-200 p-4"><summary className="cursor-pointer font-semibold">Xem lại: {a.content?.title}</summary>
            <p className="mt-3 whitespace-pre-wrap text-sm">{a.content?.description}</p>
            <p className="mt-3 text-sm font-semibold">Cách hiểu em đã nộp</p><p className="mt-1 whitespace-pre-wrap text-sm">{a.submittedResponse}</p>
            {text(p.example) && <RichMathText className="mt-3" text={text(p.example)} />}
            {text(p.solution) && <RichMathText className="mt-3" text={text(p.solution)} />}
            {Array.isArray(p.steps) && (p.steps as Record<string, unknown>[]).map((s, i) => <p key={i} className="mt-3 whitespace-pre-wrap text-sm">{text(s.title)} {text(s.content)}</p>)}
            <TutorFeedback activity={a} />
          </details>;
        })}
        {!reviewBeforeFinish && !current && !feedbackActivity && run.data?.activities.filter(a => a.question && done(a)).map(a => <details key={a.activityRunId} className="rounded-xl border border-slate-200 p-4"><summary className="cursor-pointer font-semibold">Xem lại câu {a.activityOrder}</summary><RichMathText className="mt-3" text={a.question!.question.questionText} />
          <SubmittedActivityImage activity={a} />
          {a.learningFeedback ? <><Feedback feedback={a.learningFeedback} /><TutorFeedback activity={a} /></> : <button className="mt-3 underline" onClick={() => void run.refetch()}>Tải lời giải sau khi nộp cả bộ</button>}</details>)}
      </div>
      </div>
    </section>
  </div>;
}

function SetScores({ result }: { result: V4SessionEvaluationResultDto }) {
  if (!result.totalQuestions) return null;
  const scoreText = (score: number) => `${score.toLocaleString("vi-VN", { maximumFractionDigits: 1 })}/10`;
  return <div className="mt-4 grid gap-4 md:grid-cols-2">
    <section aria-label="Điểm theo đáp án đúng" className="rounded-xl border border-indigo-200 bg-white p-5 dark:border-indigo-800 dark:bg-slate-900">
    <h4 className="font-semibold">Điểm theo đáp án đúng</h4>
    <p className="mt-2 text-3xl font-bold tabular-nums">{result.overallScore == null ? "Đang chờ chấm" : scoreText(result.overallScore)}</p>
    <p className="mt-2 text-sm">Đúng {result.correctQuestions ?? 0}/{result.totalQuestions} câu{(result.unresolvedQuestions ?? 0) > 0 ? ` · ${result.unresolvedQuestions} câu đang chờ chấm` : ` · Sai hoặc chưa trả lời ${result.totalQuestions - (result.correctQuestions ?? 0)} câu`}.</p>
    <p className="mt-1 text-xs">Tính trên toàn bộ {result.totalQuestions} câu. Câu sai, bỏ trống hoặc ghi “chưa biết/không biết” được 0 điểm.</p>
    <p className="mt-1 text-xs">Câu trắc nghiệm tính theo phương án đã chọn; phần giải thích được xét ở điểm AI bên dưới.</p>
    </section>
    <section aria-label="Điểm AI tổng hợp" className="rounded-xl border border-violet-200 bg-white p-5 dark:border-violet-800 dark:bg-slate-900">
      <h4 className="font-semibold">Điểm AI tổng hợp</h4>
      <p className="mt-2 text-3xl font-bold tabular-nums">{result.aiOverallScore == null ? result.aiGradingInProgress ? "AI đang chấm…" : "Chưa có điểm AI" : scoreText(result.aiOverallScore)}</p>
      <p className="mt-2 text-sm">Đánh giá cả đáp án và cách trình bày trên toàn bộ {result.totalQuestions} câu.</p>
      {(result.aiMissingRequiredReasoning ?? 0) > 0 && <p className="mt-2 text-sm">{result.aiMissingRequiredReasoning} câu thiếu phần giải thích bắt buộc hoặc chỉ ghi “không biết”: 0 điểm ở phần AI tổng hợp.</p>}
      {(result.aiUnresolvedQuestions ?? 0) > 0 && <p className="mt-2 text-sm">Còn {result.aiUnresolvedQuestions} câu chưa có kết quả AI. Chưa chốt điểm tổng khi chưa đủ kết quả.</p>}
      {(result.aiReasoningReview?.analyzedAnswers ?? 0) > 0 && <p className="mt-2 text-sm">Cách giải: {result.aiReasoningReview!.validExplanations} câu tốt, {result.aiReasoningReview!.weakExplanations} câu cần bổ sung, {result.aiReasoningReview!.invalidExplanations} câu chưa đạt.</p>}
      <p className="mt-2 text-xs">Điểm AI dựa trên tiêu chí chấm của từng câu; không lấy trung bình riêng các câu làm được. Xem nhận xét từng câu bên dưới.</p>
    </section>
  </div>;
}

function clock(seconds: number): string {
  const h = Math.floor(seconds / 3600), m = Math.floor((seconds % 3600) / 60), sec = seconds % 60;
  return `${h > 0 ? `${h}:` : ""}${String(m).padStart(h > 0 ? 2 : 1, "0")}:${String(sec).padStart(2, "0")}`;
}
function formatDuration(seconds: number): string {
  const m = Math.floor(seconds / 60);
  return m < 1 ? "chưa tới 1 phút" : m < 60 ? `${m} phút` : `${Math.floor(m / 60)} giờ ${m % 60} phút`;
}
/** Worked example: the student predicts each step before revealing it, then compares with the answer. */
function WorkedExample({ index, example }: { index: number; example: { question: string; steps: string[]; answer: string } }) {
  const [shown, setShown] = useState(0);
  const total = example.steps.length;
  return <section className="rounded-lg border border-slate-200 bg-white p-4 dark:border-slate-700 dark:bg-slate-900">
    <p className="text-xs font-semibold uppercase tracking-wider text-indigo-600">Ví dụ mẫu {index}</p>
    <RichMathText className="mt-2 whitespace-pre-wrap text-sm" text={example.question} />
    {total > 0 && <ol className="mt-3 space-y-2">{example.steps.slice(0, shown).map((s, i) => <li key={i} className="rounded-md bg-slate-50 p-2 text-sm dark:bg-slate-800">
      <span className="mr-2 font-semibold">Bước {i + 1}.</span><RichMathText className="inline whitespace-pre-wrap" text={s} /></li>)}</ol>}
    {shown < total ? <button type="button" className="mt-3 rounded-lg border px-3 py-1.5 text-sm" onClick={() => setShown(v => v + 1)}>
      {shown === 0 ? "Thử tự nghĩ bước 1, rồi xem" : `Xem bước ${shown + 1}/${total}`}</button>
      : example.answer && <p className="mt-3 text-sm"><strong>Đáp án: </strong>{example.answer}</p>}
  </section>;
}
function text(value: unknown): string { return typeof value === "string" || typeof value === "number" ? String(value) : ""; }
function Feedback({ feedback: f }: { feedback: QuestionLearningFeedbackDto }) {
  return <section aria-label="Phản hồi câu trả lời" className="space-y-3 rounded-xl border border-indigo-200 bg-indigo-50/60 p-5 text-slate-900">
    <h3 className="text-lg font-semibold">{f.isCorrect == null ? "Đã lưu bài, đang chờ chấm" : f.isCorrect ? "Đáp án đúng" : "Cùng sửa câu này"}</h3>
    <p className="text-xs text-slate-500">{f.status === "Reviewed" ? "Kết quả đã xử lý" : f.status === "NeedsExplanation" ? "Chưa có phần trình bày để đánh giá" : f.status === "AiReviewUncertain" ? "AI chưa thể kết luận phần trình bày" : f.status === "PendingTeacherReview" ? "Còn chờ giáo viên xác nhận" : "Phản hồi ban đầu · nhận xét sâu có thể bổ sung sau"}</p>
    <div className="grid gap-3 sm:grid-cols-2"><div className="rounded-lg bg-white p-3"><p className="text-xs text-slate-500">Em đã trả lời</p><RichMathText className="mt-1" text={f.submittedAnswer} /></div><div className="rounded-lg bg-white p-3"><p className="text-xs text-slate-500">Đáp án tham khảo</p><RichMathText className="mt-1" text={f.correctAnswer} /></div></div>
    <div><p className="font-semibold">Lời giải ngân hàng · nguyên văn</p><RichMathText className="mt-1 whitespace-pre-wrap" text={f.explanation || "Câu này chưa có lời giải được biên soạn."} /></div>
    <details><summary className="cursor-pointer font-semibold">Cách tiếp cận dạng bài</summary><RichMathText className="mt-2 whitespace-pre-wrap" text={f.methodGuide} /></details>
    <p className="rounded-lg border border-indigo-100 bg-white p-3 text-sm">{f.nextStep}</p>
    {f.aiReasoningFeedback && <div className="rounded-lg border border-violet-200 bg-white p-3 text-sm"><h4 className="font-semibold">AI chấm phần trình bày · {f.aiReasoningScore == null ? "Chưa có điểm" : `${f.aiReasoningScore}/10`}</h4><RichMathText className="mt-2 whitespace-pre-wrap" text={f.aiReasoningFeedback} /></div>}
  </section>;
}
function TutorFeedback({ activity, automatic = false }: { activity: ActivityRunDto; automatic?: boolean }) {
  const actor = useAuthStore(s => s.user);
  const [requested, setRequested] = useState(automatic || !!activity.aiFeedback);
  const query = useQuery({ queryKey: ["learning-tutor", actor?.centerId, actor?.userId, activity.activityRunId], queryFn: () => getActivityAiFeedback(activity.activityRunId),
    initialData: activity.aiFeedback ?? undefined, enabled: requested, staleTime: Infinity, retry: false, refetchOnWindowFocus: false });
  const value = query.data;
  const waiting = requested && query.isFetching;
  const unavailable = !!query.error || value?.status === "Unavailable";
  const understanding: Record<string, string> = { Understood: "Cách hiểu phù hợp", PartlyUnderstood: "Hiểu đúng một phần, cần bổ sung", Misunderstood: "Có điểm cần sửa", NotEnoughContext: "Cần diễn giải thêm để đánh giá" };
  return <section aria-label="Nhận xét trợ giảng AI" aria-busy={waiting} className="mt-4 space-y-3 rounded-xl border border-violet-200 bg-violet-50 p-5 text-slate-900">
    <h3 className="font-semibold">Trợ giảng AI · tiếng Việt</h3>
    {!requested && <button className="rounded-lg border border-violet-200 bg-white px-3 py-2 text-sm font-semibold" onClick={() => setRequested(true)}>Nhờ AI nhận xét và giải thích</button>}
    <div role="status" aria-live="polite" aria-atomic="true">
      {waiting && <div className="flex items-start gap-3 rounded-lg border border-violet-200 bg-white p-3 text-sm">
        <span aria-hidden="true" className="mt-0.5 h-5 w-5 shrink-0 animate-spin rounded-full border-2 border-violet-200 border-t-violet-600 motion-reduce:animate-none" />
        <div><p className="font-semibold">AI đang soạn câu trả lời…</p><p className="mt-1">AI đang đọc bài và chuẩn bị nhận xét. Em có thể tiếp tục học trong lúc chờ.</p></div>
      </div>}
      {!waiting && unavailable && <p className="text-sm">{value?.comment || "Chưa lấy được nhận xét AI. Bài làm vẫn được giữ. Em có thể thử lại."}</p>}
      {!waiting && value?.status === "Generated" && <p className="text-sm font-semibold">AI đã hoàn tất nhận xét.</p>}
    </div>
    {unavailable && <button type="button" disabled={waiting} className="rounded-lg border border-violet-200 bg-white px-3 py-2 text-sm font-semibold disabled:cursor-wait disabled:opacity-60" onClick={() => void query.refetch()}>{waiting ? "Đang nhận xét…" : "Thử nhận xét AI lại"}</button>}
    {!waiting && value?.status === "Generated" && <><p className="text-sm font-semibold">{understanding[value.understanding] ?? "Nhận xét tham khảo"}</p><RichMathText className="whitespace-pre-wrap text-sm" text={value.comment} />
      <h4 className="font-semibold">{activity.content ? "Cách hiểu đúng và ví dụ của AI" : "Lời giải riêng của AI"}</h4><RichMathText className="whitespace-pre-wrap text-sm" text={value.aiSolution} />
      <h4 className="font-semibold">Điểm cần sửa / bước tiếp theo</h4><RichMathText className="whitespace-pre-wrap text-sm" text={value.correction} />
      <p className="text-xs text-slate-500">Nhận xét AI để hỗ trợ học; không thay điểm chấm hoặc xác nhận thành thạo. {value.generatedAt && new Date(value.generatedAt).toLocaleString("vi-VN")}</p></>}
  </section>;
}
function SubmittedActivityImage({ activity }: { activity: ActivityRunDto }) {
  const actor = useAuthStore(s => s.user);
  const token = text(activityDraft(activity).drawingUploadToken);
  const image = useQuery({ queryKey: ["activity-image", actor?.centerId, actor?.userId, activity.activityRunId, token],
    queryFn: ({ signal }) => getActivityAttachment(activity.activityRunId, signal), enabled: !!token, retry: false });
  const [url, setUrl] = useState<string | null>(null);
  useEffect(() => {
    if (!image.data) return;
    const next = URL.createObjectURL(image.data); setUrl(next);
    return () => URL.revokeObjectURL(next);
  }, [image.data]);
  if (!token) return null;
  return <details className="mt-3 rounded-xl border p-3"><summary className="cursor-pointer font-semibold">Ảnh bài làm đã nộp</summary>
    {url && <img src={url} alt="Ảnh bài làm đã nộp" className="mt-3 h-auto max-w-full rounded-lg" />}
    {image.isPending && <p role="status">Đang tải ảnh…</p>}
    {image.error && <button type="button" className="mt-2 underline" onClick={() => void image.refetch()}>Thử tải ảnh lại</button>}
  </details>;
}

function Activity({ activity: a, subjectId, onSubmitted, paused, activeTool, onActiveToolChange, draftGuard, onDraftSaved, onDeferred }: {
  activity: ActivityRunDto; subjectId: string; paused: boolean; activeTool: AssistantToolTab | null;
  onActiveToolChange: (tool: AssistantToolTab | null) => void;
  onSubmitted: (res: ActivitySubmissionResponseDto, response: string) => void;
  draftGuard?: React.RefObject<(() => Promise<boolean>) | null>;
  onDraftSaved?: (draft: string, revision: number) => void;
  onDeferred?: () => void;
}) {
  const restored = activityDraft(a);
  const [initialSeconds] = useState(typeof restored.timeSpentSeconds === "number" ? restored.timeSpentSeconds : 0);
  const [answer, setAnswer] = useState(text(restored.finalAnswer));
  const [reasoning, setReasoning] = useState(text(restored.reasoningText));
  const [drawingUploadToken, setDrawingUploadToken] = useState(text(restored.drawingUploadToken));
  const [attachmentBusy, setAttachmentBusy] = useState(false);
  const [attachmentError, setAttachmentError] = useState("");
  const attachmentSequence = useRef(0);
  const [errorStep, setErrorStep] = useState(text(restored.selectedErrorStep));
  const draftRevision = useRef(a.draftRevision);
  const draftSaveQueue = useRef(Promise.resolve());
  const conflictingSave = useRef<Awaited<ReturnType<typeof saveActivityDraft>> | null>(null);
  const [lastSaved, setLastSaved] = useState(a.draftPayload ?? "");
  const [notice, setNotice] = useState("");
  const [conflict, setConflict] = useState(false);
  const [submissionId] = useState(() => crypto.randomUUID());
  // Time spent excludes paused periods.
  const activeMs = useRef(0);
  const since = useRef<number | null>(Date.now());
  useEffect(() => {
    if (paused && since.current != null) { activeMs.current += Date.now() - since.current; since.current = null; }
    else if (!paused && since.current == null) since.current = Date.now();
  }, [paused]);
  const elapsedSeconds = () => Math.floor((activeMs.current + (since.current != null ? Date.now() - since.current : 0)) / 1000);
  const q = a.question?.question;
  const { subjects } = useStudentSubjects();
  const mathInput = usesMathInput(subjects.find((s) => s.subjectId === subjectId)?.subjectCode);
  const payload = (a.content?.payload ?? {}) as Record<string, unknown>;
  const steps = Array.isArray(payload.steps) ? payload.steps as Record<string, unknown>[] : [];
  const workedExamples = Array.isArray(payload.examples) ? (payload.examples as Record<string, unknown>[])
    .map(e => ({ question: text(e.question), steps: Array.isArray(e.steps) ? (e.steps as unknown[]).map(text).filter(Boolean) : [], answer: text(e.answer) }))
    .filter(e => e.question) : [];
  const currentDraft = JSON.stringify({ readyToSubmit: answered(a), clientSubmissionId: text(restored.clientSubmissionId) || submissionId, timeSpentSeconds: initialSeconds, finalAnswer: answer, reasoningText: reasoning, drawingUploadToken: drawingUploadToken || undefined, selectedErrorStep: errorStep, ...(onDeferred && deferred(a) ? { deferred: true } : {}) });
  const save = useMutation({ mutationFn: (draft: string) => {
    // Autosave, pause and navigation can all flush in the same render. Serialize them
    // and read the last acknowledged revision when sending, not from a stale render.
    const saving = draftSaveQueue.current.then(async () => {
      if (conflictingSave.current) return conflictingSave.current;
      const res = await saveActivityDraft(a.activityRunId, { expectedRevision: draftRevision.current,
        draftPayload: JSON.stringify({ ...JSON.parse(draft), timeSpentSeconds: initialSeconds + elapsedSeconds() }) });
      if (res.hasConflict) conflictingSave.current = res;
      else draftRevision.current = res.draftRevision;
      return res;
    });
    draftSaveQueue.current = saving.then(() => undefined, () => undefined);
    return saving;
  },
    onSuccess: (res, draft) => { if (res.hasConflict) { setConflict(true); setNotice("Phiên bản bản nháp chưa đồng bộ với máy chủ. Giữ nội dung hiện tại và tải lại bài để xem bản đã lưu; không tự ghi đè."); }
      else { onDraftSaved?.(JSON.stringify({ ...JSON.parse(draft), timeSpentSeconds: initialSeconds + elapsedSeconds() }), res.draftRevision); setLastSaved(draft); setNotice("Đã lưu bản nháp trên server."); } },
    onError: e => setNotice(`Chưa đồng bộ bản nháp: ${e.message}. Nội dung vẫn ở màn hình; hãy lưu lại trước khi đóng.`) });
  const submit = useMutation({ mutationFn: async (skipped: boolean) => {
    if (drawingUploadToken && !skipped && currentDraft !== lastSaved) {
      if ((await save.mutateAsync(currentDraft)).hasConflict) throw new Error("Bản nháp đã thay đổi. Hãy mở lại bài trước khi nộp.");
    }
    return submitActivity(a.activityRunId, { clientSubmissionId: text(restored.clientSubmissionId) || submissionId,
    questionId: q ? q.questionId : undefined, finalAnswer: skipped ? "SKIPPED" : answer, skipped, reasoningText: reasoning || undefined,
    drawingUploadToken: skipped ? undefined : drawingUploadToken || undefined,
    selectedErrorStep: errorStep || undefined, timeSpentSeconds: elapsedSeconds() }); },
    onSuccess: (res, skipped) => onSubmitted(res, skipped ? "Đã bỏ qua câu này" : answer) });
  useEffect(() => {
    if (!draftGuard) return;
    draftGuard.current = async () => {
      if (conflict || save.isPending || submit.isPending || assist.isPending || scanning || attachmentBusy || attachmentError) return false;
      if (currentDraft === lastSaved || (!answer && !reasoning && !errorStep && !drawingUploadToken && !lastSaved)) return true;
      try { return !(await save.mutateAsync(currentDraft)).hasConflict; } catch { return false; }
    };
    return () => { draftGuard.current = null; };
  });
  const defer = async () => {
    if (!onDeferred) { submit.mutate(true); return; }
    try {
      const draft = JSON.stringify({ ...JSON.parse(currentDraft), deferred: true });
      if (draft !== lastSaved && (await save.mutateAsync(draft)).hasConflict) return;
      onDeferred();
    } catch { /* The draft mutation displays the error and keeps the current question open. */ }
  };
  const [hints, setHints] = useState<AssistanceResponseDto[]>([]);
  // Ba phương thức nhập cho bài làm và giải thích trắc nghiệm: bàn phím / vẽ trên A4 (có thước,
  // compa, tam giác, trục Oxy cho bài hình học) / ảnh chụp. Kết quả quét đổ
  // vào ô giải thích cho trắc nghiệm, hoặc ô bài làm cho tự luận; nháp server
  // không đổi.
  const actorUser = useAuthStore(s => s.user);
  const [inputMode, setInputMode] = useWorkInputMode(subjectId);
  const [scanning, setScanning] = useState(false);
  const [scanMsg, setScanMsg] = useState("");
  const [photoUrl, setPhotoUrl] = useState<string | null>(null);
  const boardRef = useRef<ScratchpadInlinePanelHandle>(null);
  const photoInputRef = useRef<HTMLInputElement>(null);
  useEffect(() => {
    if (!text(restored.drawingUploadToken)) return;
    const controller = new AbortController();
    const sequence = attachmentSequence.current;
    void getActivityAttachment(a.activityRunId, controller.signal).then(blob => {
      const reader = new FileReader();
      reader.onload = () => {
        if (!controller.signal.aborted && sequence === attachmentSequence.current) setPhotoUrl(String(reader.result));
      };
      reader.readAsDataURL(blob);
    }).catch(() => {
      if (!controller.signal.aborted && sequence === attachmentSequence.current)
        setAttachmentError("Chưa tải được ảnh đã lưu. Hãy thử tải lại ảnh hoặc xóa ảnh đính kèm trước khi nộp.");
    });
    return () => controller.abort();
    // Restore once for this activity; uploads and removals invalidate this request.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [a.activityRunId]);
  const attachImage = async (blob: Blob, dataUrl: string) => {
    const sequence = ++attachmentSequence.current;
    setPhotoUrl(dataUrl); setDrawingUploadToken(""); setAttachmentError(""); setAttachmentBusy(true);
    try {
      const uploaded = await prepareAttemptAttachmentUpload(blob);
      if (sequence === attachmentSequence.current) setDrawingUploadToken(uploaded.drawingUploadToken);
      return sequence === attachmentSequence.current;
    } catch {
      if (sequence === attachmentSequence.current) setAttachmentError("Chưa tải được ảnh lên. Hãy thử lại hoặc xóa ảnh trước khi nộp.");
      return false;
    } finally { if (sequence === attachmentSequence.current) setAttachmentBusy(false); }
  };
  const removeImage = () => {
    attachmentSequence.current++; setPhotoUrl(null); setDrawingUploadToken(""); setAttachmentError(""); setScanMsg("");
  };
  // One single work box for question activities: the student writes the
  // whole solution once; the submitted final answer is derived from it.
  const workText = reasoning || answer;
  const handleWorkChange = (v: string) => {
    setReasoning(v);
    setAnswer(deriveFinalAnswer(v, q?.questionType, q?.answerEvaluationMode, !mathInput));
  };
  const applyScan = (scanned: string) => {
    const lines = scanned.split("\n").map(s => s.trim()).filter(Boolean);
    if (!lines.length) { setScanMsg("Không đọc được chữ viết trong ảnh. Hãy viết rõ hơn hoặc gõ bằng bàn phím."); return; }
    if (q?.options?.length) setReasoning(scanned.trim());
    else if (q) handleWorkChange(scanned.trim());
    else setAnswer(scanned.trim());
    setScanMsg("Đã quét nội dung vào bài làm. Hãy kiểm tra lại trước khi nộp.");
  };
  const runScan = async (imageDataUrl: string) => {
    setScanning(true); setScanMsg("");
    try { applyScan(await transcribeHandwriting(imageDataUrl)); }
    catch (e) { const err = e as { response?: { data?: { detail?: string } } }; setScanMsg(err?.response?.data?.detail || "Không thể nhận dạng chữ viết lúc này. Hãy thử lại hoặc gõ bằng bàn phím."); }
    finally { setScanning(false); }
  };
  const handleScanBoard = async () => {
    if (scanning || attachmentBusy || save.isPending) return;
    setAttachmentBusy(true);
    try {
      const snap = boardRef.current ? await boardRef.current.exportSnapshot() : null;
      if (!snap) { setAttachmentBusy(false); setScanMsg("Hãy viết bài giải lên giấy A4 trước khi quét."); return; }
      if (await attachImage(snap.blob, snap.dataUrl)) await runScan(snap.dataUrl);
    } catch { setAttachmentBusy(false); setScanMsg("Chưa chụp được bài làm trên A4. Hãy thử lại."); }
  };
  const handlePhotoFile = async (file: File | null) => {
    if (!file || scanning || attachmentBusy || save.isPending) return;
    setAttachmentBusy(true);
    try { const { blob, dataUrl } = await readScratchpadPhoto(file); if (await attachImage(blob, dataUrl)) await runScan(dataUrl); }
    catch (e) { setAttachmentBusy(false); setScanMsg(e instanceof Error ? e.message : "Không đọc được tệp ảnh."); }
  };
  const addHints = (list: AssistanceResponseDto[]) => setHints(h => [...h, ...list].filter((x, i, all) => all.findIndex(y => y.hintLevel === x.hintLevel) === i)
    .sort((x, y) => (x.hintLevel ?? 0) - (y.hintLevel ?? 0)));
  const assist = useMutation({ mutationFn: (step: number) => requestActivityAssistance(a.activityRunId, { stepIndex: step }), onSuccess: r => addHints([r]) });
  const saveDraft = save.mutate;
  useEffect(() => {
    // A hint request writes the same activity row; saving at the same moment would be reported as a conflict.
    if (conflict || attachmentBusy || attachmentError || save.isPending || submit.isPending || assist.isPending || currentDraft === lastSaved || (!answer && !reasoning && !errorStep && !drawingUploadToken && !lastSaved)) return;
    const timer = setTimeout(() => saveDraft(currentDraft), 1200);
    return () => clearTimeout(timer);
  }, [currentDraft, lastSaved, answer, reasoning, errorStep, drawingUploadToken, scanning, attachmentBusy, attachmentError, conflict, save.isPending, submit.isPending, assist.isPending, saveDraft]);
  const independent = a.activityType === "IndependentCheck" || a.activityType === "TransferChallenge";
  // Re-open hints already revealed for this activity (e.g. after pausing or reloading); the server does not count them again.
  const restoredHints = useRef(false);
  useEffect(() => {
    if (restoredHints.current || independent || !a.assistanceRequestedCount) return;
    restoredHints.current = true;
    void Promise.all(Array.from({ length: a.assistanceRequestedCount }, (_, i) => requestActivityAssistance(a.activityRunId, { stepIndex: i })))
      .then(addHints).catch(() => undefined);
  }, [a.activityRunId, a.assistanceRequestedCount, independent]);
  // Pausing flushes the draft immediately instead of waiting for the autosave delay.
  useEffect(() => {
    if (paused && !conflict && !attachmentBusy && !attachmentError && !scanning && currentDraft !== lastSaved && (answer || reasoning || errorStep || drawingUploadToken || lastSaved)) save.mutate(currentDraft);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [paused]);
  const lastHint = hints[hints.length - 1];
  const moreHints = !lastHint || !!lastHint.hasMoreHints;
  const field = "mt-2 w-full rounded-lg border border-slate-300 bg-white p-3 dark:bg-slate-900";
  const toolOpen = mathInput && !!q && !!activeTool;
  const insertToolResult = (value: string) => {
    if (q?.options?.length) setReasoning(current => current ? `${current} ${value}` : value);
    else handleWorkChange(workText ? `${workText} ${value}` : value);
  };
  const smallAction = "rounded-lg px-3 py-1.5 text-xs font-semibold cursor-pointer disabled:opacity-60 transition-[background-color,transform] duration-150 ease-out active:scale-[0.97] motion-reduce:transform-none";
  const layout = !q ? "space-y-5" : `grid items-start gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]${toolOpen ? " xl:grid-cols-[minmax(0,4fr)_minmax(0,5fr)_minmax(0,4fr)]" : ""}`;
  return <form className={layout} onSubmit={e => { e.preventDefault();
    if (scanning || attachmentBusy || attachmentError) { setNotice("Hãy chờ ảnh tải xong hoặc xử lý lỗi ảnh đính kèm trước khi nộp."); return; }
    // RichMathEditor không có thuộc tính required như textarea: chặn nộp
    // trống ở đây thay cho kiểm tra của trình duyệt trước đây.
    if (q && !q.options?.length && !workText.trim()) { setNotice("Hãy viết bài làm trước khi nộp câu này."); return; }
    if (q?.options?.length && !answer.trim()) { setNotice("Hãy chọn đáp án trước khi lưu câu này."); return; }
    if (q?.options?.length && q.reasoningRequired && !reasoning.trim()) { setNotice("Hãy giải thích vì sao em chọn đáp án này trước khi nộp."); return; }
    if (onDeferred) {
      const draft = JSON.stringify({ ...JSON.parse(currentDraft), readyToSubmit: true, deferred: false });
      void save.mutateAsync(draft).then(res => { if (!res.hasConflict) onDeferred(); }).catch(() => {});
    } else submit.mutate(false); }}>
    <div className={q ? "min-w-0 space-y-4 lg:sticky lg:top-4" : "space-y-5"}>
      <div><div className="flex items-start justify-between gap-3"><p className="text-sm font-semibold text-indigo-600 dark:text-indigo-300">{a.stage || activityNames[a.activityType] || a.activityType} · Câu / hoạt động {a.activityOrder}</p>
        {q && <BookmarkButton questionId={q.questionId} />}</div>
        {independent && <p className="mt-2 rounded-lg bg-amber-50 p-3 text-sm text-amber-900">Tự làm, không có gợi ý hoặc lời giải trước khi nộp. Kết quả còn qua chấm và kiểm duyệt bằng chứng.</p>}</div>
      {a.content && <article className="space-y-3 rounded-xl bg-slate-50 p-4 dark:bg-slate-800"><h3 className="text-lg font-semibold">{a.content.title}</h3>
        {a.content.description && <p className="whitespace-pre-wrap text-sm leading-relaxed">{a.content.description}</p>}
        {steps.map((step, i) => <div className="rounded-lg border border-slate-200 p-3" key={i}><p className="font-medium">{text(step.title) || `Bước ${i + 1}`}</p><p className="mt-1 whitespace-pre-wrap text-sm">{text(step.content) || text(step.explanation)}</p></div>)}
        {workedExamples.length > 0 ? workedExamples.map((ex, i) => <WorkedExample key={i} index={i + 1} example={ex} />) : <>
          {text(payload.example) && <p className="whitespace-pre-wrap text-sm"><strong>Ví dụ: </strong>{text(payload.example)}</p>}
          {text(payload.solution) && <p className="whitespace-pre-wrap text-sm"><strong>Cách giải đã xuất bản: </strong>{text(payload.solution)}</p>}</>}
        {text(payload.notice) && <p className="text-sm text-amber-700">{text(payload.notice)}</p>}
        {text(payload.prompt) && <p className="text-sm font-medium">{text(payload.prompt)}</p>}
      </article>}
      {q && <article className="rounded-xl border border-slate-200 p-4 sm:p-5 dark:border-slate-700"><RichMathText text={q.questionText} className="whitespace-pre-wrap text-base leading-relaxed" /><QuestionImage questionId={q.questionId} hasImage={q.hasImage ?? false} />
        {q.options?.length > 0 && <fieldset className="mt-4 space-y-2"><legend className="sr-only">Chọn đáp án</legend>{q.options.map(o => <label className="flex cursor-pointer gap-3 rounded-xl border border-slate-200 p-3 dark:border-slate-700" key={o.optionId}>
          <input required type="radio" name={`answer-${a.activityRunId}`} value={o.optionId} checked={answer === o.optionId} onChange={e => setAnswer(e.target.value)} /><span>{o.label}. <RichMathText text={o.text} /></span></label>)}</fieldset>}
      </article>}
      {hints.length > 0 && <section aria-label="Gợi ý" className="space-y-3 rounded-xl border border-amber-200 bg-amber-50 p-4 text-slate-900">
        {hints.map(h => <div key={h.hintLevel}><p className="text-xs font-semibold text-amber-700">Gợi ý {h.hintLevel}/{h.totalHints} · {h.hintTitle}</p>
          <RichMathText className="mt-1 whitespace-pre-wrap text-sm leading-relaxed" text={h.explanation} /></div>)}
        {lastHint?.policyNotice && <p className="text-xs text-amber-800">{lastHint.policyNotice}</p>}
      </section>}
    </div>
    <div className="min-w-0 space-y-4">
      {a.activityType === "FindError" && <label className="block text-sm font-medium">Bước nào sai?<input required className={field} value={errorStep} onChange={e => setErrorStep(e.target.value)} placeholder="Số bước" /></label>}
      <WorkToolbar showModes={true} mode={inputMode} onModeChange={setInputMode} showTools={mathInput && !!q} activeTool={toolOpen ? activeTool : null}
        onToggleTool={tool => onActiveToolChange(activeTool === tool ? null : tool)} />
      {inputMode === "draw" && <div className="space-y-2">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <span className="text-xs text-slate-500 dark:text-slate-400">Giấy A4 có thước, compa, tam giác và trục Oxy</span>
          <button type="button" onClick={() => void handleScanBoard()} disabled={scanning || attachmentBusy || save.isPending} className={`${smallAction} bg-indigo-600 text-white hover:bg-indigo-700`}>{attachmentBusy ? "Đang tải ảnh…" : scanning ? "Đang quét…" : "Đính kèm và quét bài làm trên A4"}</button>
        </div>
        <div className="h-[calc(100vh-17rem)] min-h-[520px]"><ScratchpadInlinePanel ref={boardRef} centerId={actorUser?.centerId ?? ""} userId={actorUser?.userId ?? ""} clientSubmissionId={`mission:${a.activityRunId}`} backgroundImageUrl={photoUrl} onAttachSnapshot={(blob, url) => { if (!attachmentBusy && !save.isPending) void attachImage(blob, url); }} questionNode={q ? <RichMathText text={q.questionText} /> : a.content ? <span className="font-semibold">{a.content.title}</span> : undefined} /></div>
      </div>}
      {inputMode === "photo" && <div className="space-y-2">
        <input ref={photoInputRef} type="file" accept="image/png,image/jpeg,image/webp" className="hidden" aria-label="Chọn ảnh bài giải" onChange={e => { const f = e.target.files?.[0] ?? null; e.target.value = ""; void handlePhotoFile(f); }} />
        <button type="button" onClick={() => photoInputRef.current?.click()} disabled={scanning || attachmentBusy || save.isPending} className="w-full cursor-pointer rounded-xl border-2 border-dashed border-slate-300 px-4 py-6 text-center disabled:opacity-60 dark:border-slate-600">
          <span className="block text-sm font-semibold">{attachmentBusy ? "Đang tải ảnh…" : scanning ? "Đang quét ảnh…" : photoUrl || drawingUploadToken ? "Đổi ảnh bài giải" : "Chụp hoặc tải ảnh bài giải lên"}</span>
          <span className="mt-1 block text-xs text-slate-500 dark:text-slate-400">Ảnh được đính kèm bài nộp, giữ nguyên hình vẽ và đồ thị; chữ được quét vào ô bài làm.</span>
        </button>
      </div>}
      {(photoUrl || drawingUploadToken) && <section aria-label="Ảnh đính kèm bài làm" className="space-y-3 rounded-xl border border-slate-200 p-3 dark:border-slate-700">
        <p className="text-sm font-semibold">Ảnh đính kèm bài làm</p>
        {photoUrl && <details><summary className="cursor-pointer text-sm font-medium"><img src={photoUrl} alt="Ảnh bài giải đính kèm" className="mb-2 max-h-32 rounded-lg border object-contain" />Xem ảnh lớn</summary><img src={photoUrl} alt="Ảnh bài giải kích thước lớn" className="mt-3 h-auto w-full rounded-lg" /></details>}
        <p className="text-xs text-slate-500">{attachmentBusy ? "Đang tải ảnh lên…" : drawingUploadToken ? "Ảnh sẽ được lưu cùng bản nháp và bài nộp. Hình vẽ vẫn được giữ khi không quét ra chữ." : "Ảnh chưa tải lên thành công."}</p>
        <div className="flex flex-wrap gap-2">
          {photoUrl && <button type="button" disabled={scanning || attachmentBusy} onClick={() => void runScan(photoUrl)} className={smallAction}>Quét lại chữ</button>}
          {attachmentError && photoUrl && <button type="button" disabled={attachmentBusy || scanning || save.isPending} onClick={() => { void fetch(photoUrl).then(r => r.blob()).then(blob => attachImage(blob, photoUrl)); }} className={smallAction}>Thử tải ảnh lại</button>}
          <button type="button" disabled={attachmentBusy || scanning || save.isPending} onClick={removeImage} className={smallAction}>Xóa ảnh đính kèm</button>
        </div>
      </section>}
      {attachmentError && <p role="alert" className="text-sm text-red-600">{attachmentError}</p>}
      {scanMsg && <p role="status" className="text-xs font-medium text-indigo-700 dark:text-indigo-300">{scanMsg}</p>}
      {!q?.options?.length && (q ? <div><span className="text-sm font-medium">Bài làm của em</span><div className="mt-2"><WorkTextBox math={mathInput} label="Bài làm của em" value={workText} onChange={handleWorkChange} minHeight="120px" placeholder={answerWorkPlaceholder(mathInput)} /></div><div className="mt-2"><GradedAnswerPreview answer={answer} questionType={q.questionType} evaluationMode={q.answerEvaluationMode} wholeWork={!mathInput} /></div></div>
        : <label className="block text-sm font-medium">{a.activityType === "FindError" ? "Sửa lại bước sai" : "Em hiểu hoặc rút ra điều gì?"}<textarea required rows={3} className={field} value={answer} onChange={e => setAnswer(e.target.value)} /></label>)}
      {q?.options?.length ? <div><span className="text-sm font-medium">Giải thích vì sao em chọn đáp án này{q.reasoningRequired ? " (bắt buộc)" : " (nếu có)"}</span><div className="mt-2"><WorkTextBox math={mathInput} label="Giải thích vì sao em chọn đáp án này" value={reasoning} onChange={setReasoning} minHeight="96px" placeholder={answerReasoningPlaceholder(mathInput)} /></div></div> : null}
      {notice && <p role="status" className="text-sm text-slate-500">{notice}</p>}
      {(submit.error || assist.error) && <p role="alert" className="rounded-lg bg-rose-50 p-3 text-sm text-rose-800">{extractProblemDetails(submit.error ?? assist.error).message}</p>}
      <div className="flex flex-wrap gap-3"><button disabled={submit.isPending || save.isPending || assist.isPending || conflict || scanning || attachmentBusy || !!attachmentError} type="submit" className="rounded-xl bg-indigo-600 px-5 py-3 font-semibold text-white disabled:opacity-40">{submit.isPending ? "Đang lưu bài…" : q ? onDeferred ? "Lưu đáp án và tiếp tục" : "Nộp câu trả lời" : "Hoàn thành hoạt động"}</button>
        <button type="button" disabled={save.isPending || conflict || scanning || attachmentBusy || !!attachmentError} className="rounded-xl border px-4 py-3" onClick={() => save.mutate(currentDraft)}>Lưu bản nháp</button>
        {q && <button type="button" disabled={submit.isPending || save.isPending || assist.isPending || conflict || scanning || attachmentBusy || !!attachmentError} className="rounded-xl border px-4 py-3" onClick={() => void defer()}>{onDeferred ? "Để làm sau" : "Bỏ qua câu này"}</button>}
        {!independent && <button type="button" disabled={assist.isPending || !moreHints || scanning || attachmentBusy || save.isPending} className="rounded-xl border border-amber-300 px-4 py-3 text-amber-900 disabled:opacity-50 dark:text-amber-200"
          onClick={() => assist.mutate(hints.length)}>{assist.isPending ? "Đang mở gợi ý…" : hints.length === 0 ? "Gợi ý" : moreHints ? `Gợi ý tiếp (${hints.length + 1}/${lastHint?.totalHints ?? "?"})` : "Đã mở hết gợi ý"}</button>}
      </div>
    </div>
    {toolOpen && <div className="min-w-0 lg:col-span-2 xl:col-span-1 xl:sticky xl:top-4">
      <SideAssistantWorkspace hideScratchpadTab activeTab={activeTool!} onChangeTab={onActiveToolChange} onClose={() => onActiveToolChange(null)} onInsertResult={insertToolResult}
        centerId={actorUser?.centerId ?? ""} userId={actorUser?.userId ?? ""} clientSubmissionId={`mission:${a.activityRunId}`} />
    </div>}
  </form>;
}
