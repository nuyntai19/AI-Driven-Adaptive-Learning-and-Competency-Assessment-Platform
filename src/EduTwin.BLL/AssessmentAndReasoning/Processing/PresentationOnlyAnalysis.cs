using System.Text.Json;
using EduTwin.BLL.Recommendations.Planning;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Recommendations;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.AssessmentAndReasoning.Processing;

/// <summary>Uses the existing durable job queue for advisory combined grading of a completed learning-path exercise.
/// The server-owned correlation prefix distinguishes this work from authoritative grading; no new grade is created.</summary>
public static class PresentationOnlyAnalysis
{
    public const string Prefix = "presentation-only:";
    public static bool IsRequested(AIAnalysisJob job) => job.CorrelationId.StartsWith(Prefix, StringComparison.Ordinal);
    public static bool IsSelfGradedCheck(LearningPathSessionRun run) => run.Session.PolicyVersion == LearningPathV4Data.Policy &&
        new[] { "isPlacement", "isMilestoneExam" }.Any(name =>
            run.PolicySnapshot?.RootElement.TryGetProperty(name, out var value) == true && value.ValueKind == JsonValueKind.True);

    // Called under evaluator's student lock after the whole check has been submitted.
    // Existing completed checks can acquire their missing analysis once; failures are not endlessly requeued on GET.
    public static async Task<int> QueueAsync(EduTwinDbContext db, LearningPathSessionRun run, List<Attempt> attempts,
        List<ReasoningAnalysis> analyses, List<AIAnalysisJob> jobs, DateTime now, CancellationToken ct)
    {
        if (run.Session.PolicyVersion != LearningPathV4Data.Policy) return 0;
        var ids = attempts.Select(a => a.AttemptId).ToList();
        var questionIds = attempts.Select(a => a.QuestionId).Distinct().ToList();
        var questions = await db.Questions.IgnoreQueryFilters().AsNoTracking()
            .Where(q => q.CenterId == run.CenterId && questionIds.Contains(q.QuestionId))
            .Select(q => new { q.QuestionId, q.ReasoningRequired, q.QuestionType }).ToDictionaryAsync(q => q.QuestionId, ct);
        var images = (await db.AttemptAttachments.AsNoTracking().Where(a => a.CenterId == run.CenterId && ids.Contains(a.AttemptId))
            .Select(a => a.AttemptId).ToListAsync(ct)).ToHashSet();
        var added = 0;
        foreach (var attempt in attempts.Where(a => !a.Skipped && a.Status == AttemptStatus.Completed))
        {
            if (!questions.TryGetValue(attempt.QuestionId, out var question)) continue;
            var hasEvidence = ReasoningEvidencePolicy.HasEvidence(attempt.ReasoningText, images.Contains(attempt.AttemptId), question.QuestionType, attempt.FinalAnswer);
            if (analyses.Any(a => a.AttemptId == attempt.AttemptId) ||
                question.ReasoningRequired && !hasEvidence ||
                !ReasoningEvidencePolicy.HasText(attempt.FinalAnswer) && !hasEvidence) continue;
            var job = jobs.SingleOrDefault(j => j.AttemptId == attempt.AttemptId);
            if (job == null || IsRequested(job) || job.Status != AIJobStatus.Completed) continue;
            job.CorrelationId = Prefix + attempt.AttemptId;
            job.Status = AIJobStatus.Pending; job.AvailableAt = now; job.StartedAt = null; job.CompletedAt = null;
            job.LeaseOwner = null; job.LeaseUntil = null; job.RetryCount = 0; job.LastErrorCode = null; job.LastErrorMessage = null;
            job.UpdatedAt = now; job.RowVersion++; added++;
        }
        return added;
    }
}
