using System.Text.Json;
using EduTwin.BLL.DigitalTwin;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Recommendations;
using EduTwin.DAL.AssessmentAndReasoning;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class AutoGradedSelfStudyProgressTests
{
    [Fact]
    public async Task CorrectPractice_UpdatesMasteryImmediately_WithoutAiOrTeacher_AndDoesNotDoubleCount()
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Practice", "101");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        var activity = run.Activities.First();
        var q = await f.Db.Questions.SingleAsync(q => q.QuestionId == activity.Question!.Question!.QuestionId);
        var request = new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = q.QuestionId, FinalAnswer = q.CorrectAnswer };
        await f.Execution.SubmitActivityAsync(f.Center, f.Student, activity.ActivityRunId, request);
        var attempt = await f.Db.Attempts.SingleAsync();
        Assert.Equal(AttemptStatus.Completed, attempt.Status);
        Assert.All(await f.Db.AIAnalysisJobs.ToListAsync(), j => Assert.Equal(AIJobStatus.Completed, j.Status));
        var evidence = await f.Db.EvidenceAssessments.SingleAsync();
        Assert.False(evidence.RequiresTeacherReview);
        Assert.Equal(.5m, evidence.ReasoningWeight);
        Assert.Empty(await f.Db.ReasoningAnalyses.ToListAsync());
        var before = (await f.Db.KnowledgeTwins.SingleAsync()).MasteryPercentage;
        Assert.True(before > 0);
        Assert.Equal(before, (await f.Db.TwinUpdateHistories.SingleAsync()).NewMastery);
        await f.Execution.SubmitActivityAsync(f.Center, f.Student, activity.ActivityRunId, request);
        await new AutoGradedSelfStudyProgress(f.Db).RecordAsync(attempt, DateTime.UtcNow);
        await f.Db.SaveChangesAsync();
        Assert.Single(await f.Db.EvidenceAssessments.ToListAsync());
        Assert.Single(await f.Db.TwinUpdateHistories.ToListAsync());
        Assert.Equal(before, (await f.Db.KnowledgeTwins.SingleAsync()).MasteryPercentage);
    }

    [Fact]
    public async Task ExistingZeroWeightAnswer_IsRecoveredOnce_KeepingItsOriginalEvidenceAndHistory()
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Practice", "101");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        var q = await f.Db.Questions.SingleAsync(q => q.QuestionId == run.Activities.First().Question!.Question!.QuestionId);
        var attempt = new Attempt { CenterId = f.Center, StudentId = f.Student, QuestionId = q.QuestionId,
            SessionRunId = run.SessionRunId, FinalAnswer = q.CorrectAnswer, IsCorrect = true,
            IsPostFeedback = true, Status = AttemptStatus.NeedsTeacherReview, ClientSubmissionId = Guid.NewGuid(),
            ReasoningLanguage = "vi", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        f.Db.Attempts.Add(attempt); await f.Db.SaveChangesAsync();
        var original = new EvidenceAssessment { CenterId = f.Center, AttemptId = attempt.AttemptId,
            SourceType = EvidenceSourceType.AI, TrustLevel = EvidenceTrustLevel.ReviewOnly, DecisionMode = EvidenceDecisionMode.AIWeighted,
            ReasoningWeight = 0, RequiresTeacherReview = true, PolicyVersion = "old", ReasonCodes = JsonSerializer.SerializeToDocument(new[] { "REQUIRED_EVIDENCE_MISSING" }),
            CreatedAt = DateTime.UtcNow, EvaluatedAt = DateTime.UtcNow };
        f.Db.EvidenceAssessments.Add(original); await f.Db.SaveChangesAsync();
        var zero = MasteryCalculator.Calculate(new MasteryCalculationInput(0, null, 0, true, .5m, null, q.Difficulty));
        var originalHistory = await new TwinUpdateHistoryWriter(f.Db).WriteAsync(f.Center, f.Student, q.SubjectId,
            q.PrimaryTopicNodeId, attempt.AttemptId, null, EduTwin.Contracts.DigitalTwin.TwinEventSource.RuleFallback,
            zero, DateTime.UtcNow, null, default);
        await f.Db.SaveChangesAsync();
        var service = new AutoGradedSelfStudyProgress(f.Db);
        Assert.True(await service.RecordAsync(attempt, DateTime.UtcNow)); await f.Db.SaveChangesAsync();
        var successor = (await f.Db.EvidenceAssessments.OrderBy(e => e.EvidenceAssessmentId).ToListAsync()).Last();
        Assert.Equal(original.EvidenceAssessmentId, successor.SupersedesAssessmentId);
        Assert.Equal(0m, original.ReasoningWeight);
        Assert.Equal(0m, originalHistory.NewMastery);
        Assert.Equal(2, await f.Db.TwinUpdateHistories.CountAsync());
        Assert.True((await f.Db.KnowledgeTwins.SingleAsync()).MasteryPercentage > 0);
        var count = await f.Db.TwinUpdateHistories.CountAsync();
        Assert.True(await service.RecordAsync(attempt, DateTime.UtcNow)); await f.Db.SaveChangesAsync();
        Assert.Equal(count, await f.Db.TwinUpdateHistories.CountAsync());
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task RequiredReasoning_Assignments_AndSkippedAnswers_KeepTheirExistingAssessmentFlow(bool reasoning, bool assignment, bool skipped)
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Practice", "101");
        var dto = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        var run = await f.Db.LearningPathSessionRuns.Include(r => r.Session).SingleAsync();
        var q = await f.Db.Questions.SingleAsync(q => q.QuestionId == dto.Activities.First().Question!.Question!.QuestionId);
        q.ReasoningRequired = reasoning;
        var attempt = new Attempt { CenterId = f.Center, StudentId = f.Student, QuestionId = q.QuestionId,
            SessionRunId = run.SessionRunId, AssignmentId = assignment ? Guid.NewGuid() : null, IsCorrect = true, Skipped = skipped };
        Assert.False(AutoGradedSelfStudyProgress.Eligible(attempt, q, run));
    }
}
