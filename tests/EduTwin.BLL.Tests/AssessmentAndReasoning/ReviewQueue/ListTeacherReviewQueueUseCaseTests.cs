using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.AssessmentAndReasoning.ReviewQueue;
using EduTwin.BLL.AssessmentAndReasoning.Feedback;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.Assignments;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduTwin.BLL.Tests.AssessmentAndReasoning.ReviewQueue;

public sealed class ListTeacherReviewQueueUseCaseTests
{
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 10)]
    public async Task ProviderIdentifiedOffTopicWork_UsesRequiredWorkPolicyInTeacherProposal(bool required, int expected)
    {
        var f = await CreateFixtureAsync(UserRole.Teacher);
        await using var db = f.Context;
        var attempt = await db.Attempts.SingleAsync(a => a.AttemptId == 1);
        attempt.ReasoningText = "ưqfewgretn";
        (await db.Questions.SingleAsync(q => q.QuestionId == attempt.QuestionId)).ReasoningRequired = required;
        db.AttemptAttachments.Remove(await db.AttemptAttachments.SingleAsync());
        var analysis = await db.ReasoningAnalyses.SingleAsync(a => a.AnalysisId == 11);
        analysis.IsFallback = false; analysis.MethodDetected = null; analysis.ReasoningQuality = null;
        analysis.ReasoningVerdict = "Uncertain"; analysis.SuggestedScore = 10;
        await db.SaveChangesAsync();
        var result = await new ListTeacherReviewQueueUseCase(db, f.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed)).ExecuteAsync(new TeacherReviewQueueQuery(), default);
        Assert.Equal((decimal)expected, Assert.Single(result.Data!).SuggestedScore);
        Assert.Equal(10m, analysis.SuggestedScore);
    }

    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 0)]
    public async Task ExecuteAsync_NonAnswerDoesNotExposeFabricatedAiReasoningOrOverwriteTeacherQuality(bool required, int expectedProposal)
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var attempt = await context.Attempts.SingleAsync(a => a.AttemptId == 1);
        attempt.ReasoningText = "khum";
        (await context.Questions.SingleAsync(q => q.QuestionId == attempt.QuestionId)).ReasoningRequired = required;
        context.AttemptAttachments.Remove(await context.AttemptAttachments.SingleAsync());
        var analysis = await context.ReasoningAnalyses.SingleAsync(a => a.AnalysisId == 11);
        analysis.ReasoningQuality = 100;
        analysis.OverrideReasoningQuality = 75;
        analysis.SuggestedScore = 10;
        await context.SaveChangesAsync();

        var result = await new ListTeacherReviewQueueUseCase(context, fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed)).ExecuteAsync(new TeacherReviewQueueQuery(), default);
        var item = Assert.Single(result.Data!);
        Assert.Null(item.MethodDetected);
        Assert.Null(item.AnalysisConfidence);
        Assert.Null(item.OriginalReasoningQuality);
        Assert.Equal(75, item.ReasoningQuality);
        Assert.Equal((decimal)expectedProposal, item.SuggestedScore);
        Assert.Equal(EduTwin.BLL.AssessmentAndReasoning.ReasoningEvidencePolicy.MissingFeedback, item.AnalysisFeedback);
        Assert.Equal("RuleBased", item.FeedbackOrigin);
        Assert.Equal(100, analysis.ReasoningQuality);
    }

    [Fact]
    public async Task ExecuteAsync_OwnedStudents_ReturnsOnlyCurrentUnresolvedEvidence()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Data!);
        Assert.Equal("1", item.AttemptId);
        Assert.Equal("11", item.AnalysisId);
        Assert.True(Guid.TryParse(item.SubjectId, out _));
        Assert.Equal("answer", item.FinalAnswer);
        Assert.False(item.IsFallback);
        Assert.Equal("Teacher review required", item.AnalysisFeedback);
        Assert.Equal("Gemini", item.FeedbackOrigin);
        Assert.Equal("Saved AI solution", item.AiSolution);
        Assert.Equal(AttemptStatus.PendingAnalysis.ToString(), item.AttemptStatus);
        Assert.Equal("Reasoned solution", item.TeacherSolution);
        Assert.Equal("A valid alternative method is accepted", item.ExpectedReasoning);
        Assert.Equal("Alternative algebra", item.MethodDetected);
        Assert.True(item.HasAttachment);
        Assert.Equal(EvidenceTrustLevel.ReviewOnly.ToString(), item.Evidence.TrustLevel);
        Assert.Equal(0m, item.Evidence.ReasoningWeight);
        Assert.True(item.Evidence.RequiresTeacherReview);
        Assert.Equal(1, result.TotalItems);
    }

    [Fact]
    public async Task ExecuteAsync_TeacherQualityOverrideKeepsOriginalAiQualitySeparate()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var analysis = await context.ReasoningAnalyses.SingleAsync(a => a.AnalysisId == 11);
        analysis.ReasoningQuality = 82;
        analysis.OverrideReasoningQuality = 0;
        await context.SaveChangesAsync();
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, new StubClassOwnershipGuard(OwnershipDecision.Allowed));
        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);
        var item = Assert.Single(result.Data!);
        Assert.Equal(0m, item.ReasoningQuality);
        Assert.Equal(82m, item.OriginalReasoningQuality);
    }

    [Fact]
    public async Task ExecuteAsync_OtherTeachersClass_ReturnsForbiddenAndPassesToken()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var guard = new StubClassOwnershipGuard(OwnershipDecision.Forbidden);
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, guard);
        using var cancellation = new CancellationTokenSource();

        var result = await sut.ExecuteAsync(
            new TeacherReviewQueueQuery { ClassId = Guid.NewGuid() },
            cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal(EduTwin.Contracts.Common.ErrorCodes.ForbiddenResource, result.ErrorCode);
        Assert.Equal(cancellation.Token, guard.Token);
    }

    [Fact]
    public async Task ExecuteAsync_CenterManagerRole_ReturnsForbiddenResource()
    {
        var fixture = await CreateFixtureAsync(UserRole.CenterManager);
        await using var context = fixture.Context;
        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(EduTwin.Contracts.Common.ErrorCodes.ForbiddenResource, result.ErrorCode);
    }

    [Fact]
    public async Task ExecuteAsync_StudentRole_FailsClosed()
    {
        var fixture = await CreateFixtureAsync(UserRole.Student);
        await using var context = fixture.Context;
        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(EduTwin.Contracts.Common.ErrorCodes.ForbiddenResource, result.ErrorCode);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task ExecuteAsync_InvalidPagination_ReturnsValidationFailed(int page, int pageSize)
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(
            new TeacherReviewQueueQuery { Page = page, PageSize = pageSize },
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(EduTwin.Contracts.Common.ErrorCodes.ValidationFailed, result.ErrorCode);
    }

    [Fact]
    public async Task ExecuteAsync_FreePracticeAttempt_IsNeverIncludedInReviewQueue()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;

        // Add a free practice attempt (AssignmentId = null) for the student with unresolved evidence requiring review
        var freePracticeAttemptId = 99UL;
        var freePracticeAnalysisId = 999UL;
        var freePracticeEvidenceId = 9999UL;
        var now = DateTime.UtcNow;

        context.Attempts.Add(new Attempt
        {
            CenterId = fixture.Tenant.CenterId!.Value,
            AttemptId = freePracticeAttemptId,
            StudentId = fixture.StudentId,
            QuestionId = 1,
            AssignmentId = null, // Free-practice
            FinalAnswer = "free practice answer",
            ReasoningLanguage = "en",
            ClientSubmissionId = Guid.NewGuid(),
            CreatedAt = now,
            UpdatedAt = now
        });

        context.ReasoningAnalyses.Add(new ReasoningAnalysis
        {
            CenterId = fixture.Tenant.CenterId!.Value,
            AnalysisId = freePracticeAnalysisId,
            AttemptId = freePracticeAttemptId,
            SchemaVersion = "1.0",
            MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"),
            Feedback = "Free practice review needed",
            AnalysisConfidence = 30m,
            OverrideVersion = 0,
            CreatedAt = now,
            UpdatedAt = now
        });

        context.EvidenceAssessments.Add(new EvidenceAssessment
        {
            CenterId = fixture.Tenant.CenterId!.Value,
            EvidenceAssessmentId = freePracticeEvidenceId,
            AttemptId = freePracticeAttemptId,
            AnalysisId = freePracticeAnalysisId,
            SourceType = EvidenceSourceType.AI,
            TrustLevel = EvidenceTrustLevel.ReviewOnly,
            DecisionMode = EvidenceDecisionMode.AIWeighted,
            ReasoningWeight = 0m,
            ReasonCodes = JsonDocument.Parse("[\"AI_CONFIDENCE_BELOW_50\"]"),
            RequiresTeacherReview = true,
            PolicyVersion = "evidence-gate-v1",
            EvaluatedAt = now,
            CreatedAt = now
        });

        await context.SaveChangesAsync();

        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // Free practice attempt 99 must NOT be in the teacher review queue
        Assert.DoesNotContain(result.Data!, item => item.AttemptId == freePracticeAttemptId.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_MultipleChoiceQuestion_ResolvesOptionIdToReadableAnswer()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var now = DateTime.UtcNow;
        var centerId = fixture.Tenant.CenterId!.Value;

        var ownedAssignment = await context.Assignments.FirstAsync(a => a.Title == "Owned Assignment");

        const ulong mcQuestionId = 20000;
        const ulong optAId = 20000;
        const ulong optBId = 20001;

        context.Questions.Add(new Question
        {
            CenterId = centerId,
            QuestionId = mcQuestionId,
            SubjectId = Guid.NewGuid(),
            QuestionText = "Cho hàm số y = 2x + 1. Tính giá trị của y khi x = 3.",
            QuestionType = EduTwin.Contracts.CurriculumAndQuestions.QuestionType.MultipleChoice,
            CorrectAnswer = "A",
            Solution = "y = 2*3 + 1 = 7",
            LanguageCode = "vi",
            MaxScore = 10,
            CreatedAt = now,
            UpdatedAt = now
        });

        context.QuestionOptions.AddRange(
            new QuestionOption
            {
                CenterId = centerId,
                OptionId = optAId,
                QuestionId = mcQuestionId,
                OptionLabel = "A",
                OptionText = "7",
                IsCorrect = true,
                OrderIndex = 1,
                CreatedAt = now,
                UpdatedAt = now
            },
            new QuestionOption
            {
                CenterId = centerId,
                OptionId = optBId,
                QuestionId = mcQuestionId,
                OptionLabel = "B",
                OptionText = "5",
                IsCorrect = false,
                OrderIndex = 2,
                CreatedAt = now,
                UpdatedAt = now
            });

        const ulong attemptId = 999;
        context.Attempts.Add(new Attempt
        {
            CenterId = centerId,
            AttemptId = attemptId,
            StudentId = fixture.StudentId,
            QuestionId = mcQuestionId,
            AssignmentId = ownedAssignment.AssignmentId,
            FinalAnswer = optAId.ToString(),
            AnswerDisplayLatex = optAId.ToString(),
            ReasoningText = optAId.ToString(),
            ReasoningLanguage = "vi",
            ClientSubmissionId = Guid.NewGuid(),
            CreatedAt = now,
            UpdatedAt = now
        });

        const ulong analysisId = 9999;
        context.ReasoningAnalyses.Add(new ReasoningAnalysis
        {
            CenterId = centerId,
            AnalysisId = analysisId,
            AttemptId = attemptId,
            SchemaVersion = "1.0",
            MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"),
            Feedback = "Teacher review required",
            AnalysisConfidence = 40m,
            OverrideVersion = 0,
            CreatedAt = now,
            UpdatedAt = now
        });

        context.EvidenceAssessments.Add(new EvidenceAssessment
        {
            CenterId = centerId,
            EvidenceAssessmentId = 99999,
            AttemptId = attemptId,
            AnalysisId = analysisId,
            SourceType = EvidenceSourceType.AI,
            TrustLevel = EvidenceTrustLevel.ReviewOnly,
            DecisionMode = EvidenceDecisionMode.AIWeighted,
            ReasoningWeight = 0m,
            ReasonCodes = JsonDocument.Parse("[\"AI_CONFIDENCE_BELOW_50\"]"),
            RequiresTeacherReview = true,
            PolicyVersion = "evidence-gate-v1",
            EvaluatedAt = now,
            CreatedAt = now
        });

        await context.SaveChangesAsync();

        var sut = new ListTeacherReviewQueueUseCase(
            context,
            fixture.Tenant,
            new StubClassOwnershipGuard(OwnershipDecision.Allowed));

        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Data!, i => i.AttemptId == attemptId.ToString());
        Assert.Equal("A. 7", item.FinalAnswer);
        Assert.Null(item.AnswerDisplayLatex);
        Assert.Null(item.ReasoningText);
        Assert.Equal("MultipleChoice", item.QuestionType);
        Assert.NotNull(item.Options);
        Assert.Equal(2, item.Options.Count);
        Assert.Contains(item.Options, o => o.OptionLabel == "A" && o.OptionText == "7" && o.IsCorrect);
        Assert.Contains(item.Options, o => o.OptionLabel == "B" && o.OptionText == "5" && !o.IsCorrect);
    }

    [Fact]
    public async Task ExecuteAsync_LegacyFeedbackMatchesStudentPresentationIncludingTeacherOverride()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var analysis = await context.ReasoningAnalyses.SingleAsync(a => a.AnalysisId == 11);
        analysis.FeedbackOrigin = "LegacySystem";
        analysis.Feedback = "Đáp án của bạn chưa đúng theo kết quả chấm xác định.";
        analysis.OverrideIsCorrect = true;
        await context.SaveChangesAsync();
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, new StubClassOwnershipGuard(OwnershipDecision.Allowed));
        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None);
        var item = Assert.Single(result.Data!);
        Assert.Equal(AnalysisFeedbackPresentation.Resolve(analysis.FeedbackOrigin, analysis.Feedback, true), item.AnalysisFeedback);
        Assert.StartsWith("Đáp án được bộ chấm tự động công nhận đúng", item.AnalysisFeedback);
        Assert.Equal("LegacySystem", item.FeedbackOrigin);
    }

    [Fact]
    public async Task ExecuteAsync_StudentDetailKeepsAssignmentOrderBeforePaginationAfterNewEvidence()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher, orderedQuestions: true);
        await using var context = fixture.Context;
        var assignmentId = (await context.Assignments.SingleAsync(a => a.Title == "Owned Assignment")).AssignmentId;
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, new StubClassOwnershipGuard(OwnershipDecision.Allowed));
        var query = new TeacherReviewQueueQuery { AssignmentId = assignmentId, StudentId = fixture.StudentId, IncludeAllQuestions = true, PageSize = 1 };
        var first = await sut.ExecuteAsync(query, CancellationToken.None);
        Assert.Equal("1", Assert.Single(first.Data!).AttemptId);
        var previous = await context.EvidenceAssessments.SingleAsync(e => e.EvidenceAssessmentId == 101);
        context.EvidenceAssessments.Add(new EvidenceAssessment
        {
            EvidenceAssessmentId = 106, CenterId = previous.CenterId, AttemptId = previous.AttemptId,
            AnalysisId = previous.AnalysisId, AnalysisOverrideVersion = previous.AnalysisOverrideVersion,
            SupersedesAssessmentId = previous.EvidenceAssessmentId, SourceType = EvidenceSourceType.TeacherOverride,
            TrustLevel = EvidenceTrustLevel.Trusted, DecisionMode = EvidenceDecisionMode.DeterministicOnly,
            ReasonCodes = JsonDocument.Parse("[]"), PolicyVersion = previous.PolicyVersion,
            EvaluatedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        var refreshed = await sut.ExecuteAsync(query, CancellationToken.None);
        var firstQuestion = Assert.Single(refreshed.Data!);
        Assert.Equal("1", firstQuestion.AttemptId);
        Assert.Equal(1u, firstQuestion.QuestionOrderIndex);
        query.Page = 2;
        var secondQuestion = Assert.Single((await sut.ExecuteAsync(query, CancellationToken.None)).Data!);
        Assert.Equal("2", secondQuestion.AttemptId);
        Assert.Equal(2u, secondQuestion.QuestionOrderIndex);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    public async Task ExecuteAsync_NormalizesQuestionNumbersForEitherStoredIndexBase(uint firstIndex)
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher, orderedQuestions: true);
        await using var context = fixture.Context;
        foreach (var aq in await context.AssignmentQuestions.ToListAsync())
            aq.OrderIndex = firstIndex + (uint)(aq.QuestionId - 1);
        await context.SaveChangesAsync();
        var assignment = await context.Assignments.SingleAsync(a => a.Title == "Owned Assignment");
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, new StubClassOwnershipGuard(OwnershipDecision.Allowed));
        var result = await sut.ExecuteAsync(new TeacherReviewQueueQuery { AssignmentId = assignment.AssignmentId,
            StudentId = fixture.StudentId, IncludeAllQuestions = true }, CancellationToken.None);
        Assert.Equal(new uint?[] { 1, 2 }, result.Data!.Select(q => q.QuestionOrderIndex));
    }

    [Fact]
    public async Task ExecuteAsync_LegacyFallbackDoesNotExposeSyntheticReasoningQuality()
    {
        var fixture = await CreateFixtureAsync(UserRole.Teacher);
        await using var context = fixture.Context;
        var analysis = await context.ReasoningAnalyses.SingleAsync(a => a.AnalysisId == 11);
        analysis.IsFallback = true;
        analysis.ReasoningQuality = 70;
        await context.SaveChangesAsync();
        var sut = new ListTeacherReviewQueueUseCase(context, fixture.Tenant, new StubClassOwnershipGuard(OwnershipDecision.Allowed));
        var item = Assert.Single((await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None)).Data!);
        Assert.Null(item.ReasoningQuality);
        Assert.Null(item.OriginalReasoningQuality);
        analysis.OverrideReasoningQuality = 0;
        await context.SaveChangesAsync();
        item = Assert.Single((await sut.ExecuteAsync(new TeacherReviewQueueQuery(), CancellationToken.None)).Data!);
        Assert.Equal(0m, item.ReasoningQuality);
        Assert.Null(item.OriginalReasoningQuality);
    }

    private static async Task<Fixture> CreateFixtureAsync(UserRole role, bool orderedQuestions = false)
    {
        var centerId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var otherStudentId = Guid.NewGuid();
        var tenant = new TenantContext();
        tenant.Initialize(centerId, teacherId, role.ToString(), 1);
        var options = new DbContextOptionsBuilder<EduTwinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var context = new EduTwinDbContext(options, tenant);
        var now = new DateTime(2026, 9, 10, 5, 0, 0, DateTimeKind.Utc);

        context.Teachers.AddRange(
            new Teacher { CenterId = centerId, TeacherId = teacherId, CreatedAt = now, UpdatedAt = now },
            new Teacher { CenterId = centerId, TeacherId = otherTeacherId, CreatedAt = now, UpdatedAt = now });
        context.Students.AddRange(
            new Student { CenterId = centerId, StudentId = studentId, FullName = "Owned Student", CreatedAt = now, UpdatedAt = now },
            new Student { CenterId = centerId, StudentId = otherStudentId, FullName = "Other Student", CreatedAt = now, UpdatedAt = now });
        context.Questions.Add(new Question
        {
            CenterId = centerId,
            QuestionId = 1,
            SubjectId = Guid.NewGuid(),
            QuestionText = "Explain the solution",
            CorrectAnswer = "42",
            Solution = "Reasoned solution",
            ExpectedReasoning = "A valid alternative method is accepted",
            LanguageCode = "en",
            MaxScore = 10,
            CreatedAt = now,
            UpdatedAt = now
        });

        var ownedClassId = Guid.NewGuid();
        var otherClassId = Guid.NewGuid();
        context.Classes.AddRange(
            new EduTwin.DAL.Organization.Class
            {
                CenterId = centerId,
                ClassId = ownedClassId,
                TeacherId = teacherId,
                ClassName = "Owned Class",
                AcademicYear = "2026-2027",
                CreatedAt = now,
                UpdatedAt = now
            },
            new EduTwin.DAL.Organization.Class
            {
                CenterId = centerId,
                ClassId = otherClassId,
                TeacherId = otherTeacherId,
                ClassName = "Other Class",
                AcademicYear = "2026-2027",
                CreatedAt = now,
                UpdatedAt = now
            });
        context.ClassStudents.AddRange(
            new ClassStudent
            {
                CenterId = centerId,
                ClassId = ownedClassId,
                StudentId = studentId,
                Status = ClassStudentStatus.Active,
                JoinedAt = now
            },
            new ClassStudent
            {
                CenterId = centerId,
                ClassId = otherClassId,
                StudentId = otherStudentId,
                Status = ClassStudentStatus.Active,
                JoinedAt = now
            });

        var ownedAssignmentId = Guid.NewGuid();
        var otherAssignmentId = Guid.NewGuid();
        if (orderedQuestions)
        {
            context.Questions.Add(new Question
            {
                CenterId = centerId, QuestionId = 2, SubjectId = Guid.NewGuid(), QuestionText = "Second question",
                CorrectAnswer = "Answer", Solution = "Second solution", LanguageCode = "en", MaxScore = 10, CreatedAt = now, UpdatedAt = now
            });
            context.AssignmentQuestions.AddRange(
                new AssignmentQuestion { CenterId = centerId, AssignmentId = ownedAssignmentId, QuestionId = 1, OrderIndex = 1, Points = 10, CreatedAt = now },
                new AssignmentQuestion { CenterId = centerId, AssignmentId = ownedAssignmentId, QuestionId = 2, OrderIndex = 2, Points = 10, CreatedAt = now });
        }
        context.Assignments.AddRange(
            new EduTwin.DAL.Assignments.Assignment
            {
                CenterId = centerId,
                AssignmentId = ownedAssignmentId,
                ClassId = ownedClassId,
                CreatedByTeacherId = teacherId,
                Title = "Owned Assignment",
                CreatedAt = now,
                UpdatedAt = now
            },
            new EduTwin.DAL.Assignments.Assignment
            {
                CenterId = centerId,
                AssignmentId = otherAssignmentId,
                ClassId = otherClassId,
                CreatedByTeacherId = otherTeacherId,
                Title = "Other Assignment",
                CreatedAt = now,
                UpdatedAt = now
            });
        context.AssignmentTargets.AddRange(
            new EduTwin.DAL.Assignments.AssignmentTarget
            {
                CenterId = centerId,
                AssignmentId = ownedAssignmentId,
                StudentId = studentId,
                CreatedAt = now,
                CreatedBy = teacherId
            },
            new EduTwin.DAL.Assignments.AssignmentTarget
            {
                CenterId = centerId,
                AssignmentId = otherAssignmentId,
                StudentId = otherStudentId,
                CreatedAt = now,
                CreatedBy = otherTeacherId
            });

        context.Attempts.AddRange(
            Attempt(1, studentId, now, ownedAssignmentId),
            Attempt(2, studentId, now.AddMinutes(1), ownedAssignmentId),
            Attempt(3, otherStudentId, now.AddMinutes(2), otherAssignmentId),
            Attempt(4, orderedQuestions ? otherStudentId : studentId, now.AddMinutes(3), orderedQuestions ? otherAssignmentId : ownedAssignmentId));
        context.ReasoningAnalyses.AddRange(
            Analysis(11, 1, now),
            Analysis(12, 2, now.AddMinutes(1)),
            Analysis(13, 3, now.AddMinutes(2)),
            Analysis(14, 4, now.AddMinutes(3)));
        context.AttemptAttachments.Add(new AttemptAttachment
        {
            AttachmentId = 1, AttemptId = 1, CenterId = centerId, FileName = "scratchpad.png",
            ContentType = "image/png", FileSizeBytes = 100, StorageKey = "test-scratchpad", UploadNonce = "test-nonce", CreatedAt = now
        });
        context.EvidenceAssessments.AddRange(
            Evidence(101, 1, 11, true, null, now),
            Evidence(102, 2, 12, false, null, now.AddMinutes(1)),
            Evidence(103, 3, 13, true, null, now.AddMinutes(2)),
            Evidence(104, 4, 14, true, null, now.AddMinutes(3)),
            Evidence(105, 4, 14, false, 104, now.AddMinutes(4)));

        await context.SaveChangesAsync();
        return new Fixture(context, tenant, studentId);

        Attempt Attempt(ulong attemptId, Guid ownerStudentId, DateTime createdAt, Guid? assignmentId = null) => new()
        {
            CenterId = centerId,
            AttemptId = attemptId,
            StudentId = ownerStudentId,
            QuestionId = orderedQuestions && attemptId == 2 ? 2UL : 1UL,
            AssignmentId = assignmentId,
            FinalAnswer = "answer",
            ReasoningLanguage = "en",
            ClientSubmissionId = Guid.NewGuid(),
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };

        ReasoningAnalysis Analysis(ulong analysisId, ulong attemptId, DateTime createdAt) => new()
        {
            CenterId = centerId,
            AnalysisId = analysisId,
            AttemptId = attemptId,
            SchemaVersion = "1.0",
            MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"),
            Feedback = "Teacher review required",
            FeedbackOrigin = "Gemini",
            AiSolution = "Saved AI solution",
            MethodDetected = "Alternative algebra",
            AnalysisConfidence = 40m,
            OverrideVersion = 0,
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };

        EvidenceAssessment Evidence(
            ulong evidenceId,
            ulong attemptId,
            ulong analysisId,
            bool requiresReview,
            ulong? supersedes,
            DateTime evaluatedAt) => new()
        {
            CenterId = centerId,
            EvidenceAssessmentId = evidenceId,
            AttemptId = attemptId,
            AnalysisId = analysisId,
            SupersedesAssessmentId = supersedes,
            SourceType = EvidenceSourceType.AI,
            TrustLevel = requiresReview ? EvidenceTrustLevel.ReviewOnly : EvidenceTrustLevel.Trusted,
            DecisionMode = EvidenceDecisionMode.AIWeighted,
            ReasoningWeight = requiresReview ? 0m : 1m,
            ReasonCodes = JsonDocument.Parse(requiresReview
                ? "[\"AI_CONFIDENCE_BELOW_50\"]"
                : "[\"AI_CONFIDENCE_80_100\"]"),
            RequiresTeacherReview = requiresReview,
            PolicyVersion = "evidence-gate-v1",
            EvaluatedAt = evaluatedAt,
            CreatedAt = evaluatedAt
        };
    }

    private sealed record Fixture(EduTwinDbContext Context, TenantContext Tenant, Guid StudentId);

    private sealed class StubClassOwnershipGuard : IClassOwnershipGuard
    {
        private readonly OwnershipDecision _decision;

        public StubClassOwnershipGuard(OwnershipDecision decision)
        {
            _decision = decision;
        }

        public CancellationToken Token { get; private set; }

        public Task<OwnershipDecision> CheckClassAccessAsync(
            Guid classId,
            CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            return Task.FromResult(_decision);
        }
    }
}
