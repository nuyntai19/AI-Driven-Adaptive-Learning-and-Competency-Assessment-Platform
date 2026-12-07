using System.Text.Json;
using EduTwin.BLL.AssessmentAndReasoning;
using EduTwin.BLL.AssessmentAndReasoning.AI;
using EduTwin.BLL.AssessmentAndReasoning.Evidence;
using EduTwin.BLL.AssessmentAndReasoning.Jobs;
using EduTwin.BLL.AssessmentAndReasoning.Processing;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Recommendations;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public class PresentationOnlyAnalysisTests
{
    [Fact]
    public async Task AnswerOnlyValidationFailure_RetriesWithRepair_WithoutInventingWorkOrChangingAnswerPoints()
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f);
        foreach (var q in await f.Db.Questions.ToListAsync()) q.ReasoningRequired = false;
        foreach (var a in await f.Db.Attempts.ToListAsync())
        { a.ReasoningText = a.FinalAnswer; a.IsCorrect = false; a.AwardedScore = 0m; }
        await f.Db.SaveChangesAsync();
        await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var job = await f.Db.AIAnalysisJobs.FirstAsync(j => j.CorrelationId.StartsWith(PresentationOnlyAnalysis.Prefix));
        var requests = new List<AnalyzeReasoningRequest>();
        var ai = new Mock<IAIService>();
        ai.Setup(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AnalyzeReasoningRequest request, CancellationToken _) => {
                requests.Add(request);
                return new AnalyzeReasoningResponse { SchemaVersion = AIAnalysisContract.SchemaVersion, Language = "vi",
                    AnswerAssessment = "Incorrect", SuggestedScore = 0, Confidence = 90, ErrorType = ErrorType.None,
                    ReasoningVerdict = request.ResponseRepairRule.HasValue ? "Uncertain" : "Invalid",
                    ReasoningQuality = 0, MissingSteps = [], RootCauseNodeIds = [], ReasoningIssues = [],
                    Feedback = "Đáp án chưa đúng. Câu này không yêu cầu giải thích; chưa có lập luận để đánh giá." };
            });
        Claim(job); await f.Db.SaveChangesAsync();
        Assert.Equal(AIAnalysisJobProcessingOutcome.RetryScheduled,
            (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        Assert.Equal("AI_RESPONSE_SEMANTIC_INVALID", job.LastErrorCode);
        Assert.Equal("Repair:ReasoningConsistency", job.LastErrorMessage);
        Assert.Empty(await f.Db.ReasoningAnalyses.ToListAsync());
        job.AvailableAt = DateTime.UtcNow.AddSeconds(-1);
        Claim(job); await f.Db.SaveChangesAsync();
        Assert.Equal(AIAnalysisJobProcessingOutcome.Completed,
            (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        Assert.Null(requests[0].ResponseRepairRule);
        Assert.Equal(AIResponseValidationRule.ReasoningConsistency, requests[1].ResponseRepairRule);
        Assert.All(requests, r => Assert.False(ReasoningEvidencePolicy.HasEvidence(r)));
        var analysis = Assert.Single(await f.Db.ReasoningAnalyses.ToListAsync());
        Assert.Equal(0m, analysis.SuggestedScore);
        Assert.Null(analysis.MethodDetected);
        Assert.All(await f.Db.Attempts.ToListAsync(), a => { Assert.False(a.IsCorrect); Assert.Equal(0m, a.AwardedScore); Assert.Equal(AttemptStatus.Completed, a.Status); });
    }

    [Theory]
    [InlineData("IndependentCheck")]
    [InlineData("Practice")]
    public async Task AnswerOnlyQuestions_CompleteCombinedAiGrading_WithoutChangingAnswerVerdicts(string purpose)
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f, purpose: purpose);
        foreach (var question in await f.Db.Questions.ToListAsync()) question.ReasoningRequired = false;
        foreach (var attempt in await f.Db.Attempts.ToListAsync()) attempt.Status = AttemptStatus.Completed;
        foreach (var job in await f.Db.AIAnalysisJobs.ToListAsync()) job.Status = AIJobStatus.Completed;
        await f.Db.SaveChangesAsync();
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(6m, result.OverallScore);
        Assert.True(result.AiGradingInProgress);
        Assert.Null(result.AiOverallScore);
        Assert.Equal(5u, result.AiUnresolvedQuestions);
        Assert.Equal(5, await f.Db.AIAnalysisJobs.CountAsync(j => j.CorrelationId.StartsWith(PresentationOnlyAnalysis.Prefix)));
        var ai = new Mock<IAIService>();
        ai.Setup(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AnalyzeReasoningRequest request, CancellationToken _) => {
                var hasWork = ReasoningEvidencePolicy.HasEvidence(request);
                return new AnalyzeReasoningResponse { SchemaVersion = AIAnalysisContract.SchemaVersion, Language = "vi",
                    MethodDetected = hasWork ? "Áp dụng quy tắc" : null, ReasoningQuality = hasWork ? 80 : 0,
                    ReasoningVerdict = hasWork ? "Valid" : "Uncertain", ErrorType = ErrorType.None,
                    AnswerAssessment = request.StudentSubmission.PreliminaryIsCorrect == true ? "Correct" : "Incorrect",
                    SuggestedScore = request.StudentSubmission.PreliminaryIsCorrect == true ? request.Question.MaxScore : 0,
                    MissingSteps = [], RootCauseNodeIds = [], Confidence = 90,
                    Feedback = "Đã đối chiếu đáp án. Câu này không bắt buộc trình bày phương pháp giải." };
            });
        foreach (var job in await f.Db.AIAnalysisJobs.ToListAsync())
        {
            Claim(job); await f.Db.SaveChangesAsync();
            Assert.Equal(AIAnalysisJobProcessingOutcome.Completed,
                (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        }
        var final = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(6m, final.OverallScore);
        Assert.Equal(6m, final.AiOverallScore);
        Assert.False(final.AiGradingInProgress);
        Assert.Equal(0u, final.AiUnresolvedQuestions);
    }

    [Fact]
    public async Task IncompleteCheck_DoesNotSendExplanationsBeforeSubmission()
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f, 1);
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal("InsufficientEvidence", result.Outcome);
        Assert.DoesNotContain(await f.Db.AIAnalysisJobs.ToListAsync(), PresentationOnlyAnalysis.IsRequested);
    }
    [Fact]
    public async Task CompletedCheck_QueuesOnlyRealExplanations_AndWorkerCannotChangeAnswerScoreOrEvidence()
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f);
        var beforeConfirm = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId, confirmSubmission: false);
        Assert.Equal("AwaitingSubmission", beforeConfirm.Outcome);
        Assert.DoesNotContain(await f.Db.AIAnalysisJobs.ToListAsync(), PresentationOnlyAnalysis.IsRequested);
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.NotEqual("PendingGrading", result.Outcome);
        Assert.Equal(2u, result.AiReasoningReview!.PendingAnswers);
        var jobs = await f.Db.AIAnalysisJobs.Where(j => j.CorrelationId.StartsWith(PresentationOnlyAnalysis.Prefix)).ToListAsync();
        Assert.Equal(2, jobs.Count);
        var original = await f.Db.Attempts.OrderBy(a => a.AttemptId).Select(a => new { a.AttemptId, a.IsCorrect, a.AwardedScore, a.Status }).ToListAsync();
        var evidenceCount = await f.Db.EvidenceAssessments.CountAsync();
        var historyCount = await f.Db.TwinUpdateHistories.CountAsync();
        var ai = Service();
        foreach (var job in jobs)
        {
            Claim(job);
            await f.Db.SaveChangesAsync();
            Assert.Equal(AIAnalysisJobProcessingOutcome.Completed,
                (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        }
        Assert.Equal(original, await f.Db.Attempts.OrderBy(a => a.AttemptId).Select(a => new { a.AttemptId, a.IsCorrect, a.AwardedScore, a.Status }).ToListAsync());
        Assert.Equal(evidenceCount, await f.Db.EvidenceAssessments.CountAsync());
        Assert.Equal(historyCount, await f.Db.TwinUpdateHistories.CountAsync());
        var final = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(result.Outcome, final.Outcome);
        Assert.Equal(0u, final.AiReasoningReview!.PendingAnswers);
        Assert.Equal(8m, final.AiReasoningReview.Score);
        Assert.Equal(2m, final.AiOverallScore);
        Assert.Equal(2u, final.AiReasoningReview.AnalyzedAnswers);
        ai.Verify(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.All(await f.Db.AIAnalysisJobs.ToListAsync(), j => Assert.Equal(AIJobStatus.Completed, j.Status));
        Assert.Equal(2, await f.Db.ReasoningAnalyses.CountAsync());
    }

    [Fact]
    public async Task PresentationFailure_PreservesFinishedCheck_StopsPolling_AndDoesNotRequeueOnEveryRead()
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f);
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var jobs = await f.Db.AIAnalysisJobs.Where(j => j.CorrelationId.StartsWith(PresentationOnlyAnalysis.Prefix)).ToListAsync();
        var ai = Service();
        ai.Setup(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Provider unavailable"));
        foreach (var job in jobs)
        {
            job.RetryCount = 1; Claim(job); await f.Db.SaveChangesAsync();
            Assert.Equal(AIAnalysisJobProcessingOutcome.FailedTerminal,
                (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        }
        var final = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(result.Outcome, final.Outcome);
        Assert.Equal(2u, final.AiReasoningReview!.FailedAnswers);
        Assert.Equal(0u, final.AiReasoningReview.PendingAnswers);
        Assert.Null(final.AiReasoningReview.Score);
        Assert.Equal(5, await f.Db.AIAnalysisJobs.CountAsync());
        Assert.Empty(await f.Db.ReasoningAnalyses.ToListAsync());
        Assert.All(await f.Db.Attempts.ToListAsync(), a => Assert.Equal(AttemptStatus.Completed, a.Status));
    }

    [Fact]
    public async Task ProviderCapacityWait_DoesNotConsumeFailureBudget_OrChangeCompletedAnswer()
    {
        using var f = new LearningPathV4Fixture();
        var run = await SubmitCheck(f);
        await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var job = await f.Db.AIAnalysisJobs.FirstAsync(j => j.CorrelationId.StartsWith(PresentationOnlyAnalysis.Prefix));
        Claim(job); await f.Db.SaveChangesAsync();
        var ai = Service();
        ai.Setup(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AIAnalysisDeferredException(TimeSpan.FromMinutes(2)));
        var earliest = DateTime.UtcNow.AddSeconds(119);
        Assert.Equal(AIAnalysisJobProcessingOutcome.RetryScheduled,
            (await Worker(f, ai.Object).ExecuteAsync(job.AnalysisJobId, "presentation-test", default)).Outcome);
        Assert.Equal(AIJobStatus.Pending, job.Status);
        Assert.Equal((byte)0, job.RetryCount);
        Assert.True(job.AvailableAt >= earliest);
        Assert.All(await f.Db.Attempts.ToListAsync(), a => Assert.Equal(AttemptStatus.Completed, a.Status));
    }

    private static void Claim(EduTwin.DAL.AssessmentAndReasoning.AIAnalysisJob job) =>
        Assert.Equal(AIAnalysisJobTransitionResult.Success, new AIAnalysisJobStateMachine().Claim(
            job, DateTime.UtcNow, "presentation-test", DateTime.UtcNow.AddMinutes(5)));

    private static Mock<IAIService> Service()
    {
        var ai = new Mock<IAIService>();
        ai.Setup(s => s.AnalyzeReasoningAsync(It.IsAny<AnalyzeReasoningRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AnalyzeReasoningResponse { SchemaVersion = AIAnalysisContract.SchemaVersion, Language = "vi",
                MethodDetected = "Áp dụng quy tắc", ReasoningQuality = 80, ErrorType = ErrorType.None,
                MissingSteps = [], RootCauseNodeIds = [], Confidence = 90, Feedback = "Lập luận rõ ràng.",
                AnswerAssessment = "Incorrect", ReasoningVerdict = "Valid", SuggestedScore = 5 });
        return ai;
    }

    private static AIAnalysisJobProcessor Worker(LearningPathV4Fixture f, IAIService ai)
    {
        var tenant = new TenantContext(); _ = tenant.BeginScope(f.Center);
        return new(f.Db, tenant, ai, new AIAnalysisRequestFactory(), new AIReasoningAnalysisBuilder(), new RuleBasedFallbackBuilder(),
            new AIAnalysisJobStateMachine(), new EvidenceGate(), new EvidenceAssessmentFactory(), TimeProvider.System);
    }

    private static async Task<MissionRunDto> SubmitCheck(LearningPathV4Fixture f, int count = 5, string purpose = "IndependentCheck")
    {
        var mission = await f.Activate(purpose, "101");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId), new StartMissionRequest { QuestionCount = 5 });
        var stored = await f.Db.LearningPathSessionRuns.SingleAsync(r => r.SessionRunId == run.SessionRunId);
        stored.PolicySnapshot = JsonSerializer.SerializeToDocument(new { isPlacement = purpose == "IndependentCheck", minimumIndependentQuestions = 3 });
        await f.Db.SaveChangesAsync();
        for (var i = 0; i < Math.Min(count, run.Activities.Count); i++)
        {
            var a = run.Activities[i];
            var q = await f.Db.Questions.SingleAsync(q => q.QuestionId == a.Question!.Question!.QuestionId);
            q.ReasoningRequired = true;
            await f.Db.SaveChangesAsync();
            var answer = i < 3 ? q.CorrectAnswer : "wrong";
            var reasoning = i is 0 or 4 ? "Em áp dụng quy tắc của câu hỏi rồi đối chiếu với dữ kiện đã cho." : i == 1 ? answer : i == 3 ? "không biết" : null;
            await f.Execution.SubmitActivityAsync(f.Center, f.Student, a.ActivityRunId,
                new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = q.QuestionId, FinalAnswer = answer, ReasoningText = reasoning ?? "không biết" });
        }
        return run;
    }
}
