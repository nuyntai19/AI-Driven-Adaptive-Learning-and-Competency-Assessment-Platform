using EduTwin.BLL.AssessmentAndReasoning.Evidence;
using EduTwin.BLL.DigitalTwin.Orchestration;
using EduTwin.BLL.Recommendations.Planning;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.CurriculumAndQuestions;
using EduTwin.Contracts.DigitalTwin;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Recommendations;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.DigitalTwin;

/// <summary>Records server-graded self-study answers independently of optional AI comments.
/// Caller holds the student's lock and transaction. Existing evidence/history is retained.</summary>
public sealed class AutoGradedSelfStudyProgress(EduTwinDbContext db)
{
    public const string ReasonCode = "SELF_STUDY_AUTO_GRADED";

    public static bool Eligible(Attempt attempt, Question question, LearningPathSessionRun? run) =>
        attempt.AssignmentId == null && attempt.SessionRunId == run?.SessionRunId &&
        run?.Session.PolicyVersion == LearningPathV4Data.Policy && run.CenterId == attempt.CenterId &&
        run.StudentId == attempt.StudentId && question.CenterId == attempt.CenterId &&
        question.QuestionId == attempt.QuestionId && !attempt.Skipped && attempt.IsCorrect.HasValue &&
        !question.ReasoningRequired && question.AnswerEvaluationMode != QuestionAnswerEvaluationMode.Manual &&
        question.QuestionType != QuestionType.Essay;

    public async Task<bool> RecordAsync(Attempt attempt, DateTime now, CancellationToken ct = default)
    {
        var run = await db.LearningPathSessionRuns.Include(r => r.Session).SingleOrDefaultAsync(r =>
            r.CenterId == attempt.CenterId && r.StudentId == attempt.StudentId && r.SessionRunId == attempt.SessionRunId, ct);
        var question = await db.Questions.SingleAsync(q => q.CenterId == attempt.CenterId && q.QuestionId == attempt.QuestionId, ct);
        if (!Eligible(attempt, question, run)) return false;
        var previous = await db.EvidenceAssessments.Where(e => e.CenterId == attempt.CenterId && e.AttemptId == attempt.AttemptId)
            .OrderByDescending(e => e.EvidenceAssessmentId).FirstOrDefaultAsync(ct);
        if (previous?.SourceType is EvidenceSourceType.TeacherApproval or EvidenceSourceType.TeacherOverride) return false;
        if (previous?.ReasonCodes.RootElement.EnumerateArray().Any(v => v.GetString() == ReasonCode) == true) return true;
        var analysis = await db.ReasoningAnalyses.SingleOrDefaultAsync(a => a.CenterId == attempt.CenterId && a.AttemptId == attempt.AttemptId, ct);
        if (analysis?.ReviewedByUserId != null || analysis?.OverriddenByUserId != null) return false;
        var decision = new EvidenceGateDecision(EvidenceSourceType.RuleFallback, EvidenceTrustLevel.Trusted,
            EvidenceDecisionMode.DeterministicOnly, attempt.IsPostFeedback ? .5m : 1m,
            attempt.IsPostFeedback ? [ReasonCode, EvidenceReasonCodes.PostFeedbackAssessment] : [ReasonCode],
            false, EvidenceGate.CurrentPolicyVersion, 0);
        var evidence = new EvidenceAssessmentFactory().Create(attempt, analysis, previous, decision, now, null);
        db.EvidenceAssessments.Add(evidence);
        var hasHistory = await db.TwinUpdateHistories.AnyAsync(h => h.CenterId == attempt.CenterId && h.AttemptId == attempt.AttemptId, ct);
        if (!hasHistory) await new BehaviorTwinUpdater(db).UpdateAsync(attempt, question.SubjectId, now, ct);
        // Replay also handles older answers and out-of-order recovery, without
        // applying an attempt twice or overwriting intervening teacher evidence.
        var result = await FallbackAnalysisRecovery.ReplayAsync(db, attempt, question, evidence, now, ct);
        var calculation = result.Calculation with {
            CalculationVersion = "self-study-replay-v1",
            Explanation = "Đã ghi nhận kết quả chấm tự động của lộ trình tự học. Nhận xét AI không chặn cập nhật năng lực."
        };
        var history = await new TwinUpdateHistoryWriter(db).WriteAsync(attempt.CenterId, attempt.StudentId,
            question.SubjectId, question.PrimaryTopicNodeId, attempt.AttemptId, analysis?.AnalysisId,
            TwinEventSource.RuleFallback, calculation, now, null, ct);
        history.Attempt = attempt;
        attempt.Status = AttemptStatus.Completed;
        attempt.UpdatedAt = now;
        if (analysis != null) { analysis.NeedsTeacherReview = false; analysis.UpdatedAt = now; }
        await new StudentGoalRiskUpdater(db).UpdateAsync(attempt.CenterId, attempt.StudentId, question.SubjectId, now, ct);
        await new StudentTwinUpdater(db).UpdateAsync(attempt.CenterId, attempt.StudentId, now, ct);
        return true;
    }
}
