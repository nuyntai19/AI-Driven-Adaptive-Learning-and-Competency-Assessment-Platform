using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using EduTwin.BLL.AssessmentAndReasoning.Feedback;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Assignments;
using EduTwin.Contracts.CurriculumAndQuestions;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.Assignments;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.AssessmentAndReasoning.Feedback;

public sealed class GetAttemptFeedbackUseCaseTests : IDisposable
{
    private readonly EduTwinDbContext _dbContext;
    private readonly TenantContext _tenantContext;
    private readonly Mock<IStudentOwnershipGuard> _guardMock;
    private readonly Guid _centerId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _subjectId = Guid.NewGuid();

    public GetAttemptFeedbackUseCaseTests()
    {
        var options = new DbContextOptionsBuilder<EduTwinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _tenantContext = new TenantContext();
        _tenantContext.Initialize(_centerId, _teacherId, nameof(UserRole.Teacher), 1);

        _dbContext = new EduTwinDbContext(options, _tenantContext);
        _guardMock = new Mock<IStudentOwnershipGuard>();
        _guardMock
            .Setup(g => g.CheckStudentAccessAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OwnershipDecision.Allowed);
    }

    public void Dispose() => _dbContext.Dispose();

    [Theory]
    [InlineData(true, 0, "không biết")]
    [InlineData(false, 10, "không biết")]
    [InlineData(true, 0, "ưqfewgretn")]
    [InlineData(false, 10, "ưqfewgretn")]
    public async Task RequiredButMissingWork_ProjectsAiZero_WithoutChangingCorrectAnswerOrHistoricalProposal(bool required, int expectedAiScore, string work)
    {
        var now = DateTime.UtcNow;
        AddActionQuestion(now);
        _dbContext.Questions.Local.Single().ReasoningRequired = required;
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.NeedsTeacherReview, FinalAnswer = "2", ReasoningText = work,
            ReasoningLanguage = "vi", IsCorrect = true, AwardedScore = 10m, CreatedAt = now, UpdatedAt = now });
        _dbContext.ReasoningAnalyses.Add(new ReasoningAnalysis { CenterId = _centerId, AnalysisId = 30, AttemptId = 20,
            SchemaVersion = "1.0", IsFallback = false, FeedbackOrigin = "Gemini", SuggestedScore = 10, ReasoningVerdict = "Uncertain",
            Feedback = "Đáp án đúng.", MissingSteps = JsonDocument.Parse("[]"), RootCauseNodeIds = JsonDocument.Parse("[]"),
            CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object).ExecuteAsync(20, default);
        Assert.True(result.IsSuccess);
        Assert.Equal((decimal)expectedAiScore, result.Data!.Analysis!.SuggestedScore);
        Assert.Equal(10m, result.Data.Grading.AwardedScore);
        Assert.True(result.Data.Grading.IsCorrect);
        Assert.Equal(10m, (await _dbContext.ReasoningAnalyses.SingleAsync()).SuggestedScore);
    }

    [Theory]
    [InlineData(true, "Some reasoning", false)]
    [InlineData(false, "", false)]
    [InlineData(false, "khum", false)]
    [InlineData(false, "Em không biết!", false)]
    [InlineData(false, "Some reasoning", true)]
    public async Task ExecuteAsync_ReasoningMetricsRequireSuccessfulAnalysisAndEvidence(bool fallback, string reasoning, bool expectedMetrics)
    {
        var now = DateTime.UtcNow;
        AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.Completed, FinalAnswer = "2", ReasoningText = reasoning,
            ReasoningLanguage = "vi", IsCorrect = true, AwardedScore = 10m, CreatedAt = now, UpdatedAt = now });
        _dbContext.ReasoningAnalyses.Add(new ReasoningAnalysis { CenterId = _centerId, AnalysisId = 30, AttemptId = 20,
            SchemaVersion = "1.0", IsFallback = fallback, FeedbackOrigin = "Gemini", ReasoningQuality = 70m,
            ReasoningVerdict = "Valid", Feedback = "Saved", MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"), CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object).ExecuteAsync(20, default);
        Assert.True(result.IsSuccess);
        Assert.Equal(expectedMetrics ? 70 : (int?)null, result.Data!.Analysis!.ReasoningQuality);
        Assert.Equal(expectedMetrics, result.Data.Analysis.QualityBand != null);
        Assert.Equal(expectedMetrics ? "Valid" : null, result.Data.Analysis.ReasoningVerdict);
        Assert.Equal(10m, result.Data.Grading.AwardedScore);
        if (!fallback && !expectedMetrics)
        {
            Assert.Equal(EduTwin.BLL.AssessmentAndReasoning.ReasoningEvidencePolicy.MissingFeedback, result.Data.Analysis.Feedback);
            Assert.Null(result.Data.Analysis.MethodDetected);
            Assert.Null(result.Data.Analysis.Confidence);
            Assert.Equal("RuleBased", result.Data.Analysis.FeedbackOrigin);
            Assert.Equal(70m, (await _dbContext.ReasoningAnalyses.SingleAsync()).ReasoningQuality); // Historical source is retained.
        }
    }

    private void AddActionQuestion(DateTime now) => _dbContext.Questions.Add(new Question
    {
        CenterId = _centerId, QuestionId = 10, SubjectId = _subjectId, QuestionText = "Tính x.",
        CorrectAnswer = "2", Solution = "x = 2", LanguageCode = "vi", MaxScore = 10m,
        CreatedAt = now, UpdatedAt = now
    });

    [Theory]
    [InlineData("Approved", true, false)]
    [InlineData("Adjusted", false, true)]
    public async Task ExecuteAsync_ExplicitDecisionDistinguishesApprovalFromAdjustmentEvenWithVersion(
        string decision, bool approved, bool adjusted)
    {
        var now = DateTime.UtcNow; AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.Completed, FinalAnswer = "2", ReasoningText = "x=2",
            ReasoningLanguage = "vi", IsCorrect = true, AwardedScore = 10m, CreatedAt = now, UpdatedAt = now });
        _dbContext.ReasoningAnalyses.Add(new ReasoningAnalysis { CenterId = _centerId, AnalysisId = 30, AttemptId = 20,
            SchemaVersion = "1.0", Feedback = "Saved", ReviewDecision = decision, OverrideVersion = 2,
            OverrideIsCorrect = true, OverrideAwardedScore = 9m, TeacherReviewNote = "Reviewed note",
            MissingSteps = JsonDocument.Parse("[]"), RootCauseNodeIds = JsonDocument.Parse("[]"), CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object).ExecuteAsync(20, default);
        Assert.True(result.IsSuccess);
        var evaluation = result.Data!.TeacherFinalEvaluation!;
        Assert.Equal(approved, evaluation.IsApprovedAsIs);
        Assert.Equal(adjusted, evaluation.HasTeacherOverride);
        Assert.Equal(9m, evaluation.TeacherScore);
        Assert.Equal("Reviewed note", evaluation.TeacherReviewNote);
    }

    [Theory]
    [InlineData("AI_RESPONSE_SEMANTIC_INVALID", "ResponseInvalid")]
    [InlineData("AI_PROVIDER_DAILY_QUOTA_WAIT", "QuotaWait")]
    [InlineData("AI_PROVIDER_CAPACITY_WAIT", "CapacityWait")]
    [InlineData("AI_PROVIDER_TIMEOUT", "Timeout")]
    [InlineData("AttachmentStorageUnavailable", "AttachmentUnavailable")]
    [InlineData("AI_ORDERED_TWIN_WAIT", null)]
    [InlineData("raw-provider-secret-sentinel", null)]
    public async Task ExecuteAsync_ProcessingReasonExposesOnlySafeCategory(string code, string? reason)
    {
        var now = DateTime.UtcNow; AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.PendingAnalysis, FinalAnswer = "2", ReasoningLanguage = "vi", CreatedAt = now, UpdatedAt = now });
        _dbContext.AIAnalysisJobs.Add(new AIAnalysisJob { CenterId = _centerId, AttemptId = 20, Status = AIJobStatus.Pending,
            CorrelationId = "notice-test", AvailableAt = now.AddMinutes(1), LastErrorCode = code,
            LastErrorMessage = "secret-provider-body", CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object).ExecuteAsync(20, default);
        Assert.True(result.IsSuccess);
        Assert.Equal(reason, result.Data!.AIProcessing!.Reason);
        Assert.Equal("Pending", result.Data.AIProcessing.Status);
        Assert.Equal(now.AddMinutes(1), result.Data.AIProcessing.NextAttemptAt);
        var json = JsonSerializer.Serialize(result.Data);
        Assert.DoesNotContain("secret", json);
        Assert.DoesNotContain(code, json);
    }

    [Theory]
    [InlineData(AttemptStatus.PendingAnalysis, AIJobStatus.Pending, false)]
    [InlineData(AttemptStatus.PendingAnalysis, AIJobStatus.Processing, false)]
    [InlineData(AttemptStatus.Processing, AIJobStatus.Processing, false)]
    [InlineData(AttemptStatus.Completed, AIJobStatus.Processing, false)]
    [InlineData(AttemptStatus.NeedsTeacherReview, AIJobStatus.Pending, false)]
    [InlineData(AttemptStatus.Completed, AIJobStatus.Completed, true)]
    [InlineData(AttemptStatus.NeedsTeacherReview, AIJobStatus.Completed, true)]
    [InlineData(AttemptStatus.AnalysisFailed, AIJobStatus.FallbackCompleted, true)]
    [InlineData(AttemptStatus.AnalysisFailed, AIJobStatus.FailedTerminal, true)]
    public async Task ExecuteAsync_StudentPolling_DoesNotExposeSolutionOrChangeAttemptUntilProcessingEnds(
        AttemptStatus status, AIJobStatus jobStatus, bool canViewSolution)
    {
        var now = DateTime.UtcNow;
        AddActionQuestion(now);
        var attempt = new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = status, FinalAnswer = "2", ReasoningLanguage = "vi",
            CreatedAt = now, UpdatedAt = now };
        _dbContext.Attempts.Add(attempt);
        _dbContext.AIAnalysisJobs.Add(new AIAnalysisJob { CenterId = _centerId, AttemptId = 20,
            Status = jobStatus, CorrelationId = "polling-test", AvailableAt = now,
            CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var originalVersion = attempt.RowVersion;
        var tenant = new TenantContext();
        tenant.Initialize(_centerId, _studentId, nameof(UserRole.Student), 1);
        var sut = new GetAttemptFeedbackUseCase(_dbContext, tenant, _guardMock.Object);

        // Repeated GETs reproduce the UI polling while the worker awaits Gemini.
        for (var i = 0; i < 3; i++)
        {
            var result = await sut.ExecuteAsync(20, CancellationToken.None);
            Assert.True(result.IsSuccess);
            Assert.Equal(canViewSolution, result.Data!.TeacherSolution is not null);
        }

        var persisted = await _dbContext.Attempts.AsNoTracking().SingleAsync();
        Assert.Equal(canViewSolution, persisted.SolutionExposedAt.HasValue);
        Assert.Equal(originalVersion + (canViewSolution ? 1ul : 0ul), persisted.RowVersion);
        Assert.Equal(status, persisted.Status);
        Assert.Equal("2", persisted.FinalAnswer);
    }

    [Fact]
    public async Task ExecuteAsync_TeacherViewingCompletedWork_DoesNotMarkStudentSolutionExposure()
    {
        var now = DateTime.UtcNow;
        AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.Completed, FinalAnswer = "2",
            ReasoningLanguage = "vi", CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();

        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object)
            .ExecuteAsync(20, CancellationToken.None);

        Assert.NotNull(result.Data!.TeacherSolution);
        var persisted = await _dbContext.Attempts.AsNoTracking().SingleAsync();
        Assert.Null(persisted.SolutionExposedAt);
        Assert.Equal(1ul, persisted.RowVersion);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task ExecuteAsync_ActionEligibility_RequiresTeacherEvaluationOrWholeAssignmentApproval(
        bool teacherEvaluated, bool assignmentApproved, bool expected)
    {
        var now = DateTime.UtcNow; var assignment = Guid.NewGuid();
        AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, AssignmentId = assignment, Status = AttemptStatus.Completed,
            FinalAnswer = "2", ReasoningLanguage = "vi", CreatedAt = now, UpdatedAt = now });
        if (teacherEvaluated) _dbContext.ReasoningAnalyses.Add(new ReasoningAnalysis
        {
            CenterId = _centerId, AttemptId = 20, SchemaVersion = "v1", Feedback = "Đã duyệt",
            ReviewDecision = TeacherReviewDecision.Approved, MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"), CreatedAt = now, UpdatedAt = now
        });
        if (assignmentApproved) _dbContext.StudentAssignmentProgresses.Add(new StudentAssignmentProgress
        { CenterId = _centerId, StudentId = _studentId, AssignmentId = assignment,
            TeacherFinalReviewStatus = TeacherFinalReviewStatus.Approved, CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object)
            .ExecuteAsync(20, CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Data!.Actions.CanRequestTeacherReview);
        Assert.True(result.Data.Actions.CanReportQuestion);
        Assert.False(result.Data.RetryQuota!.IsEligible);
    }

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(3, true, false)]
    [InlineData(1, false, true)]
    public async Task ExecuteAsync_RetryEligibility_IsSeparateFromQuotaAndCooldown(int used, bool cooling, bool canRetry)
    {
        var now = DateTime.UtcNow;
        AddActionQuestion(now);
        _dbContext.Attempts.Add(new Attempt { CenterId = _centerId, AttemptId = 20, QuestionId = 10,
            StudentId = _studentId, Status = AttemptStatus.AnalysisFailed, ManualRetryCount = (byte)used,
            LastManualRetryAt = now.AddSeconds(cooling ? -5 : -60), FinalAnswer = "2", ReasoningLanguage = "vi",
            CreatedAt = now, UpdatedAt = now });
        _dbContext.AIAnalysisJobs.Add(new AIAnalysisJob { CenterId = _centerId, AttemptId = 20,
            Status = AIJobStatus.FailedTerminal, CorrelationId = "test", AvailableAt = now,
            CreatedAt = now, UpdatedAt = now });
        await _dbContext.SaveChangesAsync();
        var result = await new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object)
            .ExecuteAsync(20, CancellationToken.None);
        Assert.True(result.Data!.RetryQuota!.IsEligible);
        Assert.Equal(canRetry, result.Data.RetryQuota.CanRetry);
        Assert.Equal(3 - used, result.Data.RetryQuota.ManualRetriesRemaining);
    }

    [Fact]
    public async Task ExecuteAsync_WithScratchpad_ReturnsAuthenticatedLearningAttachmentRoute()
    {
        var now = DateTime.UtcNow;
        var question = new Question
        {
            CenterId = _centerId, QuestionId = 1014, SubjectId = _subjectId,
            QuestionText = "Tính nguyên hàm.", QuestionType = QuestionType.Essay,
            AnswerEvaluationMode = QuestionAnswerEvaluationMode.Manual,
            CorrectAnswer = "F(x) + C", Solution = "Nguyên hàm từng phần.",
            LanguageCode = "vi", MaxScore = 10m, CreatedAt = now, UpdatedAt = now
        };
        var attempt = new Attempt
        {
            CenterId = _centerId, AttemptId = 5014, StudentId = _studentId,
            QuestionId = 1014, FinalAnswer = "F(x) + C", ReasoningLanguage = "vi",
            Status = AttemptStatus.NeedsTeacherReview,
            PreliminaryGradingReasonCode = "MANUAL_MODE", CreatedAt = now, UpdatedAt = now
        };
        _dbContext.Questions.Add(question);
        _dbContext.Attempts.Add(attempt);
        _dbContext.AttemptAttachments.Add(new AttemptAttachment
        {
            CenterId = _centerId, AttemptId = 5014, Attempt = attempt,
            FileName = "scratchpad.png", ContentType = "image/png",
            StorageKey = "test/scratchpad.png", FileSizeBytes = 100,
            UploadNonce = Guid.NewGuid().ToString("N"), CreatedAt = now
        });
        await _dbContext.SaveChangesAsync();

        var sut = new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object);
        var result = await sut.ExecuteAsync(5014, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("/api/v1/learning/attempts/5014/attachment", result.Data!.StudentSubmission!.AttachmentUrl);
        Assert.Equal("PendingTeacher", result.Data.Grading.Source);
        Assert.Null(result.Data.Grading.IsCorrect);
        Assert.Null(result.Data.Grading.AwardedScore);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTeacherOverrideExists_KeepsRawAIFeedbackPure_AndPopulatesTeacherEvaluationDto()
    {
        // 1. Seed Question
        var question = new Question
        {
            CenterId = _centerId,
            QuestionId = 1001,
            SubjectId = _subjectId,
            QuestionText = "Find x in 2x = 4",
            QuestionType = QuestionType.ShortAnswer,
            CorrectAnswer = "2",
            Solution = "2",
            LanguageCode = "vi",
            MaxScore = 10m,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Questions.Add(question);

        // 2. Seed Attempt
        var attempt = new Attempt
        {
            CenterId = _centerId,
            AttemptId = 5001,
            StudentId = _studentId,
            QuestionId = 1001,
            FinalAnswer = "2",
            ReasoningText = "Divide both sides by two.",
            AwardedScore = 5m,
            IsCorrect = false,
            ReasoningLanguage = "vi",
            Status = AttemptStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Attempts.Add(attempt);

        // 3. Seed ReasoningAnalysis with both AI raw and Teacher override values
        var analysis = new ReasoningAnalysis
        {
            CenterId = _centerId,
            AnalysisId = 9001,
            AttemptId = 5001,
            SchemaVersion = "1.0",
            MethodDetected = "Direct Division",
            ReasoningQuality = 60m, // Raw AI quality
            ErrorType = ErrorType.Knowledge, // Raw AI error type
            AnalysisConfidence = 85m,
            Feedback = "AI says check your arithmetic",
            FeedbackOrigin = "Gemini",
            IsFallback = false,
            NeedsTeacherReview = false,
            MissingSteps = JsonDocument.Parse("[]"),
            RootCauseNodeIds = JsonDocument.Parse("[]"),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,

            // Teacher Override fields
            OverrideVersion = 1,
            OverrideIsCorrect = true,
            OverrideAwardedScore = 10m,
            OverrideReasoningQuality = 95m, // Teacher override quality
            OverrideErrorType = ErrorType.Reasoning, // Teacher override error type
            OverrideFeedback = "Excellent reasoning and clear steps shown",
            OverrideReason = "Legitimate alternate solution",
            OverriddenByUserId = _teacherId,
            OverriddenAt = DateTime.UtcNow
        };
        _dbContext.ReasoningAnalyses.Add(analysis);
        await _dbContext.SaveChangesAsync();

        var sut = new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object);

        // Act
        var result = await sut.ExecuteAsync(5001, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);

        // Assert Raw AI block is NOT contaminated by teacher override
        var aiBlock = result.Data.Analysis;
        Assert.NotNull(aiBlock);
        Assert.True(aiBlock.IsRawAI);
        Assert.Equal(60, aiBlock.ReasoningQuality); // Must remain raw AI 60, not overridden 95
        Assert.Equal("Knowledge", aiBlock.ErrorType); // Must remain raw AI Knowledge, not overridden Reasoning
        Assert.Equal("AI says check your arithmetic", aiBlock.Feedback);
        Assert.True(aiBlock.HasTeacherOverride);

        // Assert Teacher Final Evaluation block holds the authoritative teacher override data
        var teacherBlock = result.Data.TeacherFinalEvaluation;
        Assert.NotNull(teacherBlock);
        Assert.True(teacherBlock.HasTeacherOverride);
        Assert.Equal(true, teacherBlock.TeacherIsCorrect);
        Assert.Equal(10m, teacherBlock.TeacherScore);
        Assert.Equal(95, teacherBlock.TeacherReasoningQuality);
        Assert.Equal("Reasoning", teacherBlock.TeacherErrorType);
        Assert.Equal("Excellent reasoning and clear steps shown", teacherBlock.TeacherFeedback);
    }

    [Fact]
    public async Task ExecuteAsync_WhenMultipleChoiceHasMatchedOption_ResolvesLabelAndText_AndSetsAnswerDisplayLatexToNull()
    {
        // 1. Seed Question
        var question = new Question
        {
            CenterId = _centerId,
            QuestionId = 1002,
            SubjectId = _subjectId,
            QuestionText = "Cho x + 1 = 3. Giá trị của x là?",
            QuestionType = QuestionType.MultipleChoice,
            CorrectAnswer = "A",
            Solution = "x = 2",
            LanguageCode = "vi",
            MaxScore = 10m,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Questions.Add(question);

        var option = new QuestionOption
        {
            CenterId = _centerId,
            QuestionId = 1002,
            OptionId = 2001UL,
            OptionLabel = "A",
            OptionText = "x = 2",
            IsCorrect = true,
            OrderIndex = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.QuestionOptions.Add(option);

        // 2. Seed Attempt with option ID in FinalAnswer and legacy UUID in AnswerDisplayLatex
        var legacyUuid = Guid.NewGuid();
        var attempt = new Attempt
        {
            CenterId = _centerId,
            AttemptId = 5002,
            StudentId = _studentId,
            QuestionId = 1002,
            FinalAnswer = "2001",
            AnswerDisplayLatex = legacyUuid.ToString(),
            AwardedScore = 10m,
            IsCorrect = true,
            ReasoningLanguage = "vi",
            Status = AttemptStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Attempts.Add(attempt);
        await _dbContext.SaveChangesAsync();

        var sut = new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object);

        // Act
        var result = await sut.ExecuteAsync(5002, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data.StudentSubmission);
        Assert.Equal("A. x = 2", result.Data.StudentSubmission.FinalAnswer);
        Assert.Null(result.Data.StudentSubmission.AnswerDisplayLatex);
    }

    [Fact]
    public async Task ExecuteAsync_WhenMultipleChoiceHasLegacyUnmatchedUuid_ResolvesToPhuongAnDaChon_AndSetsAnswerDisplayLatexToNull()
    {
        // 1. Seed Question without matching options
        var question = new Question
        {
            CenterId = _centerId,
            QuestionId = 1003,
            SubjectId = _subjectId,
            QuestionText = "Câu hỏi trắc nghiệm lịch sử",
            QuestionType = QuestionType.MultipleChoice,
            CorrectAnswer = "A",
            Solution = "Lời giải",
            LanguageCode = "vi",
            MaxScore = 10m,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Questions.Add(question);

        var unknownGuid = Guid.NewGuid();
        var attempt = new Attempt
        {
            CenterId = _centerId,
            AttemptId = 5003,
            StudentId = _studentId,
            QuestionId = 1003,
            FinalAnswer = unknownGuid.ToString(),
            AnswerDisplayLatex = unknownGuid.ToString(),
            AwardedScore = 0m,
            IsCorrect = false,
            ReasoningLanguage = "vi",
            Status = AttemptStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Attempts.Add(attempt);
        await _dbContext.SaveChangesAsync();

        var sut = new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object);

        // Act
        var result = await sut.ExecuteAsync(5003, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data.StudentSubmission);
        Assert.Equal("Phương án đã chọn", result.Data.StudentSubmission.FinalAnswer);
        Assert.Null(result.Data.StudentSubmission.AnswerDisplayLatex);
    }

    [Fact]
    public async Task ExecuteAsync_WhenMultipleChoiceHasObsoleteNumericOptionId_ResolvesToPhuongAnDaChon_AndSetsAnswerDisplayLatexToNull()
    {
        // 1. Seed Question with option 1001, but student attempt has deleted/obsolete option "9999"
        var question = new Question
        {
            CenterId = _centerId,
            QuestionId = 1004,
            SubjectId = _subjectId,
            QuestionText = "Câu hỏi trắc nghiệm có ID cũ",
            QuestionType = QuestionType.MultipleChoice,
            CorrectAnswer = "A",
            Solution = "Lời giải",
            LanguageCode = "vi",
            MaxScore = 10m,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Questions.Add(question);

        var option = new QuestionOption
        {
            CenterId = _centerId,
            QuestionId = 1004,
            OptionId = 1001UL,
            OptionLabel = "A",
            OptionText = "Đáp án hiện hành",
            IsCorrect = true,
            OrderIndex = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.QuestionOptions.Add(option);

        var attempt = new Attempt
        {
            CenterId = _centerId,
            AttemptId = 5004,
            StudentId = _studentId,
            QuestionId = 1004,
            FinalAnswer = "9999", // Obsolete numeric OptionId
            AnswerDisplayLatex = "9999",
            AwardedScore = 0m,
            IsCorrect = false,
            ReasoningLanguage = "vi",
            Status = AttemptStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _dbContext.Attempts.Add(attempt);
        await _dbContext.SaveChangesAsync();

        var sut = new GetAttemptFeedbackUseCase(_dbContext, _tenantContext, _guardMock.Object);

        // Act
        var result = await sut.ExecuteAsync(5004, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data.StudentSubmission);
        Assert.Equal("Phương án đã chọn", result.Data.StudentSubmission.FinalAnswer);
        Assert.Null(result.Data.StudentSubmission.AnswerDisplayLatex);
    }
}
