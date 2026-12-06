using System.Text.Json;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Recommendations;
using EduTwin.DAL.AssessmentAndReasoning;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class LearningPathReasoningReviewTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnswerOnlyExercises_DoNotReceiveZeroExplanationScore(bool missingQuality)
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, answer) => (false, answer, missingQuality ? null : 0m));
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Null(result.AiReasoningReview);
        Assert.Equal(1m, result.PracticeAccuracy);
    }

    [Fact]
    public async Task MissingAnalysisQuality_IsNotAZeroEvenWhenExplanationIsRequired()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, _) => (true, "Em áp dụng quy tắc đã học và đối chiếu với ngữ cảnh.", null));
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var review = Assert.IsType<AiReasoningReviewDto>(result.AiReasoningReview);
        Assert.Null(review.Score);
        Assert.Equal(6u, review.TotalAnswers);
        Assert.Equal(0u, review.AnalyzedAnswers);
    }

    [Fact]
    public async Task MixedSet_ScoresOnlyActualExplanations_WithoutDilutingWithAnswerOnlyItems()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (index, answer) => index == 0
            ? (true, "Giải thích bắt buộc theo quy tắc.", 90m)
            : index == 1 ? (false, "Giải thích tự nguyện có nội dung riêng.", 70m)
            : index == 2 ? (true, "Giải thích chưa có điểm AI.", null)
            : (false, answer, 0m));
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var review = Assert.IsType<AiReasoningReviewDto>(result.AiReasoningReview);
        Assert.Equal(8m, review.Score);
        Assert.Equal(2u, review.AnalyzedAnswers);
        Assert.Equal(3u, review.TotalAnswers);
        Assert.Equal(0u, review.InvalidExplanations);
        Assert.Equal(0u, review.CorrectButUnexplained);
    }

    [Fact]
    public async Task RequiredLowQualityExplanation_WithKnownZeroQuality_RemainsZero()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, _) => (true, "Em chưa biết giải thích bằng quy tắc nào.", 0m));
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var review = Assert.IsType<AiReasoningReviewDto>(result.AiReasoningReview);
        Assert.Equal(0m, review.Score);
        Assert.Equal(6u, review.InvalidExplanations);
        Assert.Equal(6u, review.CorrectButUnexplained);
    }

    [Fact]
    public async Task NonAnswerWithNullGrade_CountsInAllSixQuestions_AndShowsUnassessedReasoning()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, _) => (true, "không biết", null));
        var attempts = await f.Db.Attempts.OrderBy(a => a.AttemptId).ToListAsync();
        attempts[0].FinalAnswer = "không biết";
        attempts[0].IsCorrect = null; // Unsupported text in a math grader, as in the reported run.
        attempts[1].IsCorrect = false;
        var firstAnalysis = await f.Db.ReasoningAnalyses.SingleAsync(a => a.AttemptId == attempts[0].AttemptId);
        firstAnalysis.NeedsTeacherReview = true;
        await f.Db.SaveChangesAsync();
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(.667m, result.PracticeAccuracy);
        Assert.Contains(result.DecisionReasons, r => r.Contains("4/6"));
        var review = Assert.IsType<AiReasoningReviewDto>(result.AiReasoningReview);
        Assert.Null(review.Score); // Never fabricate an AI score of zero when no score was returned.
        Assert.Equal(6u, review.MissingExplanations);
        Assert.Equal(0u, review.AnalyzedAnswers);
        var activity = await f.Execution.GetActivityRunAsync(f.Center, f.Student, run.Activities[0].ActivityRunId);
        Assert.False(activity.LearningFeedback!.IsCorrect);
        Assert.Equal("NeedsExplanation", activity.LearningFeedback.Status);
        Assert.Equal("Test feedback", activity.LearningFeedback.AiReasoningFeedback);
    }

    [Fact]
    public async Task TrulyUnresolvedAnswer_DoesNotProduceAPercentageByExcludingIt()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, _) => (true, "Em áp dụng quy tắc đã học.", null));
        var attempt = await f.Db.Attempts.OrderBy(a => a.AttemptId).FirstAsync();
        attempt.IsCorrect = null;
        attempt.FinalAnswer = "Kết quả cần đánh giá thêm";
        await f.Db.SaveChangesAsync();
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Null(result.PracticeAccuracy);
        Assert.Contains(result.DecisionReasons, r => r.Contains("1/6"));
    }

    [Fact]
    public async Task CorrectedPercentage_WithdrawsLegacyReadyAdvice_WithoutCreatingAnotherSet()
    {
        using var f = new LearningPathV4Fixture();
        var run = await Complete(f, (_, _) => (true, "không biết", null));
        await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var path = await f.Db.LearningPaths.SingleAsync(p => p.Status == LearningPathStatus.Active);
        var plan = JsonSerializer.Deserialize<PathProposalDto>(path.PlanJson!.RootElement.GetRawText(), EduTwin.BLL.Recommendations.Planning.LearningPathV4Data.Json)!;
        plan.Milestones.Single().ReadyForCheck = true;
        path.PlanJson = JsonSerializer.SerializeToDocument(plan, EduTwin.BLL.Recommendations.Planning.LearningPathV4Data.Json);
        var decision = await f.Db.PathDecisions.SingleAsync(d => d.TriggerType == $"FollowUp:{run.SessionRunId}:ActivityOnlyCompleted");
        decision.ReasonCodes = JsonSerializer.SerializeToDocument(new[] { "READY_FOR_CHECK" });
        var attempts = await f.Db.Attempts.OrderBy(a => a.AttemptId).ToListAsync();
        attempts[0].IsCorrect = null; attempts[0].FinalAnswer = "không biết";
        attempts[1].IsCorrect = false;
        await f.Db.SaveChangesAsync();
        var sessions = await f.Db.LearningPathSessions.CountAsync();
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Contains("chưa đạt 80%", result.NextStep);
        var corrected = JsonSerializer.Deserialize<PathProposalDto>(path.PlanJson.RootElement.GetRawText(), EduTwin.BLL.Recommendations.Planning.LearningPathV4Data.Json)!;
        Assert.False(corrected.Milestones.Single().ReadyForCheck);
        Assert.Equal(sessions, await f.Db.LearningPathSessions.CountAsync());
        var count = await f.Db.PathDecisions.CountAsync();
        await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(count, await f.Db.PathDecisions.CountAsync());
    }

    private static async Task<MissionRunDto> Complete(LearningPathV4Fixture f,
        Func<int, string, (bool Required, string? Reasoning, decimal? Quality)> content)
    {
        var mission = await f.Activate("Practice", "101");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        Assert.Equal(6, run.Activities.Count);
        for (var index = 0; index < run.Activities.Count; index++)
        {
            var activity = run.Activities[index];
            var question = await f.Db.Questions.SingleAsync(q => q.QuestionId == activity.Question!.Question!.QuestionId);
            var sample = content(index, question.CorrectAnswer);
            question.ReasoningRequired = sample.Required;
            await f.Db.SaveChangesAsync();
            var submitted = await f.Execution.SubmitActivityAsync(f.Center, f.Student, activity.ActivityRunId,
                new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = question.QuestionId,
                    FinalAnswer = question.CorrectAnswer, ReasoningText = sample.Reasoning });
            var now = DateTime.UtcNow;
            f.Db.ReasoningAnalyses.Add(new ReasoningAnalysis { CenterId = f.Center, AttemptId = submitted.AttemptId!.Value,
                SchemaVersion = "1.0", ReasoningQuality = sample.Quality, IsFallback = false, Feedback = "Test feedback",
                MissingSteps = JsonSerializer.SerializeToDocument(Array.Empty<string>()),
                RootCauseNodeIds = JsonSerializer.SerializeToDocument(Array.Empty<ulong>()), CreatedAt = now, UpdatedAt = now });
            await f.Db.SaveChangesAsync();
        }
        foreach (var job in await f.Db.AIAnalysisJobs.Where(j => j.Attempt.SessionRunId == run.SessionRunId).ToListAsync())
        {
            job.Status = AIJobStatus.Completed;
            job.CompletedAt = DateTime.UtcNow;
        }
        foreach (var attempt in await f.Db.Attempts.Where(a => a.SessionRunId == run.SessionRunId).ToListAsync())
            attempt.Status = AttemptStatus.Completed;
        await f.Db.SaveChangesAsync();
        // Question requirements must be read from persisted metadata, even without tracking fix-up.
        f.Db.ChangeTracker.Clear();
        return run;
    }
}
