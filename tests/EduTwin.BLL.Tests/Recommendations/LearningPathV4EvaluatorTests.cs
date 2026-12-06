using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Recommendations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class LearningPathV4EvaluatorTests
{
    [Fact]
    public async Task UnsubmittedActivities_CannotBeMarkedPassed()
    {
        using var f = new LearningPathV4Fixture(); var mission = await f.Activate("IndependentCheck", "103");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal("InsufficientEvidence", result.Outcome);
        Assert.Equal(SessionRunStatus.InProgress, (await f.Db.LearningPathSessionRuns.SingleAsync()).Status);
    }
    [Theory]
    [InlineData(5, "Passed")]
    [InlineData(4, "Passed")]
    [InlineData(1, "NeedsSupport")]
    public async Task AutoGradedSubmissions_AreEvaluatedImmediatelyAgainstCanonicalEvidence(int correct, string outcome)
    {
        using var f = new LearningPathV4Fixture(); var mission = await f.Activate("IndependentCheck", "103");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        for (var i = 0; i < run.Activities.Count; i++)
        {
            var a = run.Activities[i]; var qid = a.Question!.Question!.QuestionId;
            await f.Execution.SubmitActivityAsync(f.Center, f.Student, a.ActivityRunId, new SubmitActivityRequest
            { ClientSubmissionId = Guid.NewGuid(), QuestionId = qid, FinalAnswer = i < correct ? $"answer-{qid % 100}" : "wrong-45" });
        }
        var pending = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(outcome, pending.Outcome);
        var historyCount = await f.Db.TwinUpdateHistories.CountAsync();
        Assert.Equal(5, historyCount); // Submission records real server-graded evidence.
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(outcome, result.Outcome);
        var decisions = await f.Db.PathDecisions.CountAsync();
        var repeated = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        Assert.Equal(outcome, repeated.Outcome); Assert.Equal(decisions, await f.Db.PathDecisions.CountAsync());
        Assert.Equal(5, await f.Db.Attempts.CountAsync());
        Assert.Equal(historyCount, await f.Db.TwinUpdateHistories.CountAsync()); // Evaluation adds no duplicate Twin changes.
    }
    [Fact]
    public async Task CorrectAnswersWithoutEvidence_CannotConfirmAnything()
    {
        using var f = new LearningPathV4Fixture(); var mission = await f.Activate("IndependentCheck", "103");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        foreach (var a in run.Activities) await f.Execution.SubmitActivityAsync(f.Center, f.Student, a.ActivityRunId,
            new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = a.Question!.Question!.QuestionId, FinalAnswer = "answer-1" });
        foreach (var a in await f.Db.Attempts.ToListAsync()) a.Status = AttemptStatus.Completed;
        foreach (var job in await f.Db.AIAnalysisJobs.ToListAsync()) job.Status = AIJobStatus.Completed;
        f.Db.EvidenceAssessments.RemoveRange(await f.Db.EvidenceAssessments.ToListAsync());
        await f.Db.SaveChangesAsync();
        Assert.Equal("InsufficientEvidence", (await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId)).Outcome);
    }
    [Fact]
    public async Task BankTooSmallForTheMinimum_ClosesTheRunWithoutAConclusion()
    {
        using var f = new LearningPathV4Fixture(); var mission = await f.Activate("IndependentCheck", "103");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        // Keep one issued question, as when the bank only holds one for this skill.
        var extra = await f.Db.ActivityRuns.Include(a => a.IssuedItems).Where(a => a.SessionRunId == run.SessionRunId).OrderBy(a => a.ActivityOrder).Skip(1).ToListAsync();
        f.Db.RemoveRange(extra.SelectMany(a => a.IssuedItems)); f.Db.RemoveRange(extra); await f.Db.SaveChangesAsync();
        var only = run.Activities[0]; var questionId = only.Question!.Question!.QuestionId;
        await f.Execution.SubmitActivityAsync(f.Center, f.Student, only.ActivityRunId, new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = questionId, FinalAnswer = $"answer-{questionId % 100}" });
        foreach (var a in await f.Db.Attempts.ToListAsync()) { a.Status = AttemptStatus.Completed; await f.Assess(a, false); }
        foreach (var j in await f.Db.AIAnalysisJobs.ToListAsync()) j.Status = AIJobStatus.Completed;
        await f.Db.SaveChangesAsync();

        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);

        Assert.Equal("Inconclusive", result.Outcome);
        Assert.Equal(SessionRunStatus.Completed, (await f.Db.LearningPathSessionRuns.SingleAsync()).Status);
    }
}
