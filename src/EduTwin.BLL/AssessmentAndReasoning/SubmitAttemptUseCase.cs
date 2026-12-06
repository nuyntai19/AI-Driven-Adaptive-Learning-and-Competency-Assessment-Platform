using System.Globalization;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Assignments;
using EduTwin.Contracts.Common;
using EduTwin.BLL.AssessmentAndReasoning.Attachments;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.Assignments;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Recommendations;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.AssessmentAndReasoning;

public sealed class SubmitAttemptUseCase : ISubmitAttemptUseCase
{
    private const string AttemptIdempotencyConstraint =
        "ux_attempts_center_id_student_id_client_submission_id";
    private const string AttachmentNonceConstraint =
        "ux_attempt_attachments_center_id_upload_nonce";
    private const string AttachmentStorageKeyConstraint =
        "ux_attempt_attachments_center_id_storage_key";
    private const string AttachmentAttemptConstraint =
        "ux_attempt_attachments_center_id_attempt_id";

    private readonly EduTwinDbContext _dbContext;
    private readonly IAttemptSubmissionValidator _validator;
    private readonly TimeProvider _timeProvider;
    private readonly IAttemptAttachmentTokenService? _attachmentTokens;
    private readonly IAttemptAttachmentStorage? _attachmentStorage;

    public SubmitAttemptUseCase(
        EduTwinDbContext dbContext,
        IAttemptSubmissionValidator validator,
        TimeProvider timeProvider,
        IAttemptAttachmentTokenService? attachmentTokens = null,
        IAttemptAttachmentStorage? attachmentStorage = null)
    {
        _dbContext = dbContext;
        _validator = validator;
        _timeProvider = timeProvider;
        _attachmentTokens = attachmentTokens;
        _attachmentStorage = attachmentStorage;
    }

    public async Task<SubmitAttemptResult> ExecuteAsync(
        SubmitAttemptRequest request,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var validation = await _validator.ValidateAsync(request, cancellationToken);

        if (!validation.IsSuccess)
        {
            if (string.IsNullOrWhiteSpace(validation.ErrorCode))
            {
                throw new InvalidOperationException("Attempt validation failed without an error code.");
            }

            return SubmitAttemptResult.Failure(validation.ErrorCode);
        }

        var submission = validation.Submission ??
            throw new InvalidOperationException("Successful attempt validation did not return a submission.");

        cancellationToken.ThrowIfCancellationRequested();

        if (submission.ExistingAttemptId.HasValue)
        {
            if (!await HasSameAttachmentPayloadAsync(submission, submission.ExistingAttemptId.Value, false, cancellationToken))
            {
                return SubmitAttemptResult.Failure(ErrorCodes.DuplicateSubmission);
            }
            return await LoadReplayAsync(submission, cancellationToken);
        }

        var attachmentPayload = ResolveAttachmentPayload(submission, true);
        if (attachmentPayload is null && !string.IsNullOrWhiteSpace(submission.DrawingUploadToken))
        {
            return SubmitAttemptResult.Failure(ErrorCodes.ValidationFailed);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        PromotedAttemptAttachment? promotedAttachment = null;

        try
        {
            if (submission.SessionRunId.HasValue)
                await Recommendations.StudentLockHelper.AcquireStudentLockAsync(_dbContext, submission.CenterId, submission.StudentId, cancellationToken);
            var boundaryAttempt = await _dbContext.Attempts
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    attempt =>
                        attempt.CenterId == submission.CenterId &&
                        attempt.StudentId == submission.StudentId &&
                        attempt.ClientSubmissionId == submission.ClientSubmissionId,
                    cancellationToken);

            if (boundaryAttempt is not null)
            {
                if (!HasSamePayload(boundaryAttempt, submission))
                {
                    return SubmitAttemptResult.Failure(ErrorCodes.DuplicateSubmission);
                }

                if (!await HasSameAttachmentPayloadAsync(submission, boundaryAttempt.AttemptId, false, cancellationToken))
                {
                    return SubmitAttemptResult.Failure(ErrorCodes.DuplicateSubmission);
                }

                return await LoadReplayAsync(
                    submission,
                    boundaryAttempt.AttemptId,
                    cancellationToken);
            }

            StudentAssignmentProgress? progress = null;
            if (submission.AssignmentId.HasValue)
            {
                progress = await _dbContext.StudentAssignmentProgresses
                    .SingleOrDefaultAsync(
                        candidate =>
                            candidate.CenterId == submission.CenterId &&
                            candidate.AssignmentId == submission.AssignmentId.Value &&
                            candidate.StudentId == submission.StudentId,
                        cancellationToken);

                if (progress is null)
                {
                    return SubmitAttemptResult.Failure(ErrorCodes.AssignmentNotAvailable);
                }
            }

            LearningPathSessionRun? sessionRun = null;
            if (submission.SessionRunId.HasValue)
            {
                sessionRun = await _dbContext.LearningPathSessionRuns
                    .Include(r => r.Session)
                    .SingleOrDefaultAsync(
                        candidate =>
                            candidate.CenterId == submission.CenterId &&
                            candidate.StudentId == submission.StudentId &&
                            candidate.SessionRunId == submission.SessionRunId.Value,
                        cancellationToken);
            }

            var isPostFeedback = await _dbContext.Attempts
                .AsNoTracking()
                .AnyAsync(
                    candidate =>
                        candidate.CenterId == submission.CenterId &&
                        candidate.StudentId == submission.StudentId &&
                        candidate.QuestionId == submission.QuestionId &&
                        candidate.SolutionExposedAt != null,
                    cancellationToken);

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var attempt = CreateAttempt(submission, now, isPostFeedback);
            var deterministicCheck = false;
            if (sessionRun?.Session.PolicyVersion == Recommendations.Planning.LearningPathV4Data.Policy)
            {
                var item = await _dbContext.IssuedItems.Include(i => i.ActivityRun)
                    .SingleOrDefaultAsync(i => i.CenterId == submission.CenterId && i.ActivityRun.SessionRunId == sessionRun.SessionRunId &&
                        i.QuestionId == submission.QuestionId, cancellationToken);
                if (item == null || item.AttemptId.HasValue || sessionRun.CurrentQuestionId != submission.QuestionId ||
                    sessionRun.Status != Contracts.Recommendations.SessionRunStatus.InProgress)
                    return SubmitAttemptResult.Failure(ErrorCodes.AssignmentNotAvailable);
                item.Attempt = attempt;
                item.UpdatedAt = now; item.RowVersion++;
                item.ActivityRun.Status = "Submitted";
                item.ActivityRun.CompletedAt = now; item.ActivityRun.UpdatedAt = now; item.ActivityRun.RowVersion++;
                // Guided practice must not appear as independent evidence to the normal Twin pipeline.
                attempt.IsPostFeedback = item.ExposureMode != "Independent" || isPostFeedback;
                deterministicCheck = item.ExposureMode == "Independent" && item.ActivityRun.ActivityType == "IndependentCheck" &&
                    (sessionRun.PolicySnapshot?.RootElement.TryGetProperty("isPlacement", out var baseline) == true && baseline.ValueKind == System.Text.Json.JsonValueKind.True ||
                     sessionRun.PolicySnapshot?.RootElement.TryGetProperty("isMilestoneExam", out var exam) == true && exam.ValueKind == System.Text.Json.JsonValueKind.True);
                if (deterministicCheck && !submission.IsCorrect.HasValue)
                {
                    // A placement/milestone check has no teacher-review queue to
                    // route an unparseable answer to: prose written for a
                    // Coordinate2D/MathEquivalent question must count as an
                    // incorrect answer, not trap the student behind a 422 they
                    // cannot act on. A broken reference answer still fails loudly.
                    if (submission.PreliminaryGradingReasonCode != PreliminaryGradingReasonCodes.UnsupportedMathFormat)
                        return SubmitAttemptResult.Failure(ErrorCodes.ValidationFailed);
                    attempt.IsCorrect = false;
                    attempt.AwardedScore = 0m;
                }
            }
            var autoGradedSelfStudy = false;
            if (sessionRun?.Session.PolicyVersion == Recommendations.Planning.LearningPathV4Data.Policy && attempt.IsCorrect.HasValue)
            {
                var question = await _dbContext.Questions.SingleAsync(q => q.CenterId == attempt.CenterId && q.QuestionId == attempt.QuestionId, cancellationToken);
                autoGradedSelfStudy = DigitalTwin.AutoGradedSelfStudyProgress.Eligible(attempt, question, sessionRun);
            }
            var job = CreateAnalysisJob(
                submission,
                attempt,
                SanitizeCorrelationId(correlationId),
                now);
            if (deterministicCheck || autoGradedSelfStudy)
            {
                // The canonical deterministic grader already supplied the result. Keep an idempotent completed job for existing clients;
                // do not enqueue an AI/teacher-review job for a self-graded assessment.
                attempt.Status = AttemptStatus.Completed;
                job.Status = AIJobStatus.Completed;
                if (!autoGradedSelfStudy) _dbContext.EvidenceAssessments.Add(new EvidenceAssessment { CenterId = submission.CenterId, Attempt = attempt,
                    SourceType = EvidenceSourceType.RuleFallback, TrustLevel = EvidenceTrustLevel.Reduced,
                    DecisionMode = EvidenceDecisionMode.DeterministicOnly, RequiresTeacherReview = false,
                    PolicyVersion = Recommendations.Planning.LearningAssessmentPolicy.Version,
                    ReasonCodes = System.Text.Json.JsonSerializer.SerializeToDocument(new[] { "AUTO_GRADED_INDEPENDENT_CHECK" }),
                    EvaluatedAt = now, CreatedAt = now });
            }

            if (progress?.Status == ProgressStatus.NotStarted)
            {
                progress.Status = ProgressStatus.InProgress;
                progress.StartedAt ??= now;
                progress.UpdatedAt = now;
                progress.UpdatedBy = submission.StudentId;
            }

            if (progress is not null)
            {
                progress.TeacherFinalReviewStatus = TeacherFinalReviewStatus.Pending;
                progress.FinalReviewedByUserId = null;
                progress.FinalReviewedAt = null;
                progress.FinalTeacherNote = null;
                progress.FinalReviewVersion++;
                progress.IsOverallAiCommentStale = true;
                progress.UpdatedAt = now;
                progress.UpdatedBy = submission.StudentId;
            }

            if (sessionRun is not null)
            {
                sessionRun.LastActivityAt = now;
                sessionRun.QuestionsAttempted++;
                if (attempt.IsCorrect == true)
                {
                    sessionRun.QuestionsCorrect++;
                }
                if (sessionRun.TotalQuestions > 0)
                {
                    sessionRun.ScoreRate = Math.Round((decimal)sessionRun.QuestionsCorrect / sessionRun.TotalQuestions, 4);
                }

                var assignedIds = Recommendations.Services.LearningSessionExecutionService.ParseQuestionIds(sessionRun.QuestionsAssigned);
                if (sessionRun.CheckpointQuestionId.HasValue && !assignedIds.Contains(sessionRun.CheckpointQuestionId.Value))
                {
                    assignedIds.Add(sessionRun.CheckpointQuestionId.Value);
                }

                var existingAttemptedIds = await _dbContext.Attempts
                    .Where(a => a.CenterId == submission.CenterId && a.SessionRunId == sessionRun.SessionRunId)
                    .Select(a => a.QuestionId)
                    .ToListAsync(cancellationToken);

                existingAttemptedIds.Add(submission.QuestionId);

                var nextQuestionId = assignedIds.FirstOrDefault(id => !existingAttemptedIds.Contains(id));
                if (nextQuestionId > 0)
                {
                    sessionRun.CurrentQuestionId = nextQuestionId;
                }
                else
                {
                    sessionRun.CurrentQuestionId = null;
                    if (!attempt.IsCorrect.HasValue && sessionRun.Session.PolicyVersion != Recommendations.Planning.LearningPathV4Data.Policy)
                    {
                        sessionRun.Status = Contracts.Recommendations.SessionRunStatus.Grading;
                        sessionRun.EvaluationStatus = Contracts.Recommendations.SessionRunEvaluationStatus.Queued;
                    }
                }
                sessionRun.UpdatedAt = now;
                sessionRun.RowVersion++;
            }

            _dbContext.Attempts.Add(attempt);
            _dbContext.AIAnalysisJobs.Add(job);

            await _dbContext.SaveChangesAsync(cancellationToken);
            if (autoGradedSelfStudy)
            {
                await new DigitalTwin.AutoGradedSelfStudyProgress(_dbContext).RecordAsync(attempt, now, cancellationToken);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            if (attachmentPayload is not null)
            {
                promotedAttachment = await _attachmentStorage!.PromoteToPermanentAsync(attachmentPayload, cancellationToken);
                _dbContext.AttemptAttachments.Add(new AttemptAttachment
                {
                    CenterId = submission.CenterId,
                    AttemptId = attempt.AttemptId,
                    UploadNonce = attachmentPayload.UploadNonce,
                    FileName = attachmentPayload.FileName,
                    ContentType = "image/png",
                    StorageKey = promotedAttachment.StorageKey,
                    FileSizeBytes = attachmentPayload.FileSizeBytes,
                    CreatedAt = now,
                    CreatedBy = submission.StudentId
                });
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);

            return SubmitAttemptResult.Success(ToAcceptedData(attempt, job));
        }
        catch (DbUpdateException exception) when (IsAttemptIdempotencyDuplicate(exception))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            await DeleteNewlyPromotedAttachmentAsync(promotedAttachment);

            var replay = await ResolveConcurrentDuplicateAsync(submission, cancellationToken);
            if (replay is not null)
            {
                return replay;
            }

            throw;
        }
        catch (DbUpdateException exception) when (IsAttachmentDuplicate(exception))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            await DeleteNewlyPromotedAttachmentAsync(promotedAttachment);
            return SubmitAttemptResult.Failure(ErrorCodes.UploadTokenAlreadyUsed);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            await DeleteNewlyPromotedAttachmentAsync(promotedAttachment);
            throw;
        }
    }

    private async Task<SubmitAttemptResult?> ResolveConcurrentDuplicateAsync(
        ValidatedAttemptSubmission submission,
        CancellationToken cancellationToken)
    {
        var existingAttempt = await _dbContext.Attempts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                attempt =>
                    attempt.CenterId == submission.CenterId &&
                    attempt.StudentId == submission.StudentId &&
                    attempt.ClientSubmissionId == submission.ClientSubmissionId,
                cancellationToken);

        if (existingAttempt is null)
        {
            return null;
        }

        if (!HasSamePayload(existingAttempt, submission))
        {
            return SubmitAttemptResult.Failure(ErrorCodes.DuplicateSubmission);
        }

        if (!await HasSameAttachmentPayloadAsync(submission, existingAttempt.AttemptId, false, cancellationToken))
        {
            return SubmitAttemptResult.Failure(ErrorCodes.DuplicateSubmission);
        }

        return await LoadReplayAsync(
            submission,
            existingAttempt.AttemptId,
            cancellationToken);
    }

    private Task<SubmitAttemptResult> LoadReplayAsync(
        ValidatedAttemptSubmission submission,
        CancellationToken cancellationToken) =>
        LoadReplayAsync(
            submission,
            submission.ExistingAttemptId ??
                throw new InvalidOperationException("Idempotent replay is missing the persisted attempt ID."),
            cancellationToken);

    private async Task<SubmitAttemptResult> LoadReplayAsync(
        ValidatedAttemptSubmission submission,
        ulong attemptId,
        CancellationToken cancellationToken)
    {
        var attempt = await _dbContext.Attempts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.CenterId == submission.CenterId &&
                    candidate.StudentId == submission.StudentId &&
                    candidate.ClientSubmissionId == submission.ClientSubmissionId &&
                    candidate.AttemptId == attemptId,
                cancellationToken) ??
            throw new InvalidOperationException("The validated replay attempt no longer exists in its tenant scope.");

        var job = await _dbContext.AIAnalysisJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.CenterId == submission.CenterId &&
                    candidate.AttemptId == attempt.AttemptId,
                cancellationToken) ??
            throw new InvalidOperationException("The persisted attempt does not have its required analysis job.");

        return SubmitAttemptResult.Success(ToAcceptedData(attempt, job));
    }

    private static Attempt CreateAttempt(
        ValidatedAttemptSubmission submission,
        DateTime now,
        bool isPostFeedback = false) =>
        new()
        {
            CenterId = submission.CenterId,
            StudentId = submission.StudentId,
            QuestionId = submission.QuestionId,
            AssignmentId = submission.AssignmentId,
            SessionRunId = submission.SessionRunId,
            FinalAnswer = submission.FinalAnswer,
            ReasoningText = submission.ReasoningText,
            AnswerDisplayLatex = submission.AnswerDisplayLatex,
            IsCorrect = submission.IsCorrect,
            AwardedScore = submission.AwardedScore,
            PreliminaryGradingReasonCode = submission.PreliminaryGradingReasonCode,
            TimeSpentSeconds = submission.TimeSpentSeconds,
            Confidence = submission.Confidence,
            AnswerChanges = submission.AnswerChanges,
            Skipped = submission.Skipped,
            ReasoningLanguage = submission.ReasoningLanguage,
            Status = AttemptStatus.PendingAnalysis,
            ClientSubmissionId = submission.ClientSubmissionId,
            ManualRetryCount = 0,
            LastManualRetryAt = null,
            SolutionExposedAt = null,
            IsPostFeedback = isPostFeedback,
            CreatedAt = now,
            CreatedBy = submission.StudentId,
            UpdatedAt = now
        };

    private static AIAnalysisJob CreateAnalysisJob(
        ValidatedAttemptSubmission submission,
        Attempt attempt,
        string correlationId,
        DateTime now) =>
        new()
        {
            CenterId = submission.CenterId,
            Attempt = attempt,
            Status = AIJobStatus.Pending,
            RetryCount = 0,
            AvailableAt = now,
            CorrelationId = correlationId,
            CreatedAt = now,
            CreatedBy = submission.StudentId,
            UpdatedAt = now
        };

    private static SubmitAttemptAcceptedDataDto ToAcceptedData(
        Attempt attempt,
        AIAnalysisJob job)
    {
        var attemptId = attempt.AttemptId.ToString(CultureInfo.InvariantCulture);
        var jobId = job.AnalysisJobId.ToString(CultureInfo.InvariantCulture);

        return new SubmitAttemptAcceptedDataDto
        {
            AttemptId = attemptId,
            AnalysisJobId = jobId,
            AttemptStatus = attempt.Status.ToString(),
            JobStatus = job.Status.ToString(),
            PollUrl = $"/api/v1/learning/analysis-jobs/{jobId}",
            PollAfterMilliseconds = 3000
        };
    }

    private static bool HasSamePayload(
        Attempt attempt,
        ValidatedAttemptSubmission submission) =>
        attempt.QuestionId == submission.QuestionId &&
        attempt.AssignmentId == submission.AssignmentId &&
        attempt.SessionRunId == submission.SessionRunId &&
        string.Equals(attempt.FinalAnswer, submission.FinalAnswer, StringComparison.Ordinal) &&
        string.Equals(attempt.ReasoningText, submission.ReasoningText, StringComparison.Ordinal) &&
        string.Equals(attempt.AnswerDisplayLatex, submission.AnswerDisplayLatex, StringComparison.Ordinal) &&
        attempt.TimeSpentSeconds == submission.TimeSpentSeconds &&
        attempt.Confidence == submission.Confidence &&
        attempt.AnswerChanges == submission.AnswerChanges &&
        attempt.Skipped == submission.Skipped;

    private AttachmentUploadTokenPayload? ResolveAttachmentPayload(
        ValidatedAttemptSubmission submission,
        bool enforceExpiry)
    {
        if (string.IsNullOrWhiteSpace(submission.DrawingUploadToken)) return null;
        if (_attachmentTokens is null || _attachmentStorage is null ||
            !_attachmentTokens.TryRead(submission.DrawingUploadToken, out var payload) || payload is null)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (payload.CenterId != submission.CenterId ||
            payload.StudentId != submission.StudentId ||
            string.IsNullOrWhiteSpace(payload.UploadNonce) ||
            string.IsNullOrWhiteSpace(payload.Sha256Hex) ||
            payload.Sha256Hex.Length != 64 ||
            !payload.Sha256Hex.All(Uri.IsHexDigit) ||
            payload.FileSizeBytes is < 1 or > 5_242_880 ||
            (enforceExpiry && payload.ExpiresAtUtc <= now))
        {
            return null;
        }

        return payload;
    }

    private async Task DeleteNewlyPromotedAttachmentAsync(PromotedAttemptAttachment? promotedAttachment)
    {
        if (promotedAttachment is not { WasNewlyPromoted: true } || _attachmentStorage is null)
        {
            return;
        }

        try
        {
            // Protect against race conditions: if another concurrent transaction won the race and committed
            // an attachment record referencing this storage key, never delete the physical file!
            var isReferenced = await _dbContext.AttemptAttachments
                .AsNoTracking()
                .AnyAsync(candidate => candidate.StorageKey == promotedAttachment.StorageKey);

            if (!isReferenced)
            {
                await _attachmentStorage.DeletePermanentAsync(promotedAttachment.StorageKey, CancellationToken.None);
            }
        }
        catch
        {
            // The periodic orphan sweep remains the crash/retry safety net.
        }
    }

    private async Task<bool> HasSameAttachmentPayloadAsync(
        ValidatedAttemptSubmission submission,
        ulong attemptId,
        bool enforceExpiry,
        CancellationToken cancellationToken)
    {
        var attachment = await _dbContext.AttemptAttachments.AsNoTracking()
            .SingleOrDefaultAsync(candidate =>
                candidate.CenterId == submission.CenterId && candidate.AttemptId == attemptId,
                cancellationToken);
        var payload = ResolveAttachmentPayload(submission, enforceExpiry);
        return attachment is null
            ? payload is null && string.IsNullOrWhiteSpace(submission.DrawingUploadToken)
            : payload is not null && string.Equals(attachment.UploadNonce, payload.UploadNonce, StringComparison.Ordinal);
    }

    private static string SanitizeCorrelationId(string correlationId)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            return "unknown";
        }

        var sanitized = string.Concat(
                correlationId.Where(character => !char.IsControl(character)))
            .Trim();

        if (sanitized.Length == 0)
        {
            return "unknown";
        }

        return sanitized.Length <= 64 ? sanitized : sanitized[..64];
    }

    private static bool IsAttemptIdempotencyDuplicate(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(
                    AttemptIdempotencyConstraint,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAttachmentDuplicate(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(AttachmentNonceConstraint, StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains(AttachmentStorageKeyConstraint, StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains(AttachmentAttemptConstraint, StringComparison.OrdinalIgnoreCase) ||
                (current.Message.Contains("attempt_attachments", StringComparison.OrdinalIgnoreCase) &&
                 current.Message.Contains("Duplicate", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }
}
