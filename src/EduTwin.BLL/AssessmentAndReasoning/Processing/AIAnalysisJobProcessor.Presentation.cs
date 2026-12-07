using EduTwin.BLL.AssessmentAndReasoning.AI;
using EduTwin.BLL.AssessmentAndReasoning.Attachments;
using EduTwin.BLL.AssessmentAndReasoning.Jobs;
using EduTwin.BLL.Recommendations;
using EduTwin.BLL.Recommendations.Planning;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.DAL.AssessmentAndReasoning;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EduTwin.BLL.AssessmentAndReasoning.Processing;

public sealed partial class AIAnalysisJobProcessor
{
    private async Task<AIAnalysisJobProcessingResult> ExecutePresentationOnlyAsync(AIAnalysisJob initialJob, Attempt attempt,
        string worker, CancellationToken ct)
    {
        var run = await _dbContext.LearningPathSessionRuns.AsNoTracking().Include(r => r.Session).SingleOrDefaultAsync(r =>
            r.CenterId == attempt.CenterId && r.StudentId == attempt.StudentId && r.SessionRunId == attempt.SessionRunId, ct);
        if (attempt.AssignmentId != null || attempt.Skipped || run == null || run.Session.PolicyVersion != LearningPathV4Data.Policy)
            return Result(initialJob.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.NotEligible);
        var context = await LoadRequestContextAsync(attempt.CenterId, attempt.QuestionId, ct);
        if (context == null) return await PresentationFailureAsync(initialJob, attempt, worker, ct);
        AnalyzeReasoningResponse response;
        string fingerprint;
        var checkpointHit = false;
        try
        {
            var images = await LoadAttachmentImagePartsAsync(attempt.CenterId, attempt.AttemptId, ct);
            IReadOnlyList<AnalyzeReasoningImagePart> questionImages = [];
            if (context.Question.HasImage)
            {
                var image = await _dbContext.QuestionImages.AsNoTracking().SingleOrDefaultAsync(i =>
                    i.CenterId == attempt.CenterId && i.QuestionId == attempt.QuestionId, ct);
                if (image == null || image.Data.Length is 0 or > CurriculumAndQuestions.QuestionImageContent.MaxBytes ||
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.Data)) != image.Sha256)
                    throw new AttemptAttachmentStorageUnavailableException("Question image unavailable.");
                questionImages = [new AnalyzeReasoningImagePart(image.Data, "image/png")];
            }
            var request = _requestFactory.Create(attempt, context.Question, context.AllowedNodes, images, context.Options, questionImages);
            if (request.StudentSubmission.ImageParts.Count != images.Count ||
                request.StudentSubmission.ImageParts.Zip(images).Any(pair => pair.First.MimeType != pair.Second.MimeType ||
                    !pair.First.Data.AsSpan().SequenceEqual(pair.Second.Data)))
                throw new AttemptAttachmentStorageUnavailableException("Student image evidence was lost while preparing the request.");
            // Answer-only exercises still need a combined AI grade. Missing work is a
            // blocker only when that question actually requires an explanation.
            if (!ReasoningEvidencePolicy.HasEvidence(request) &&
                (context.Question.ReasoningRequired || !ReasoningEvidencePolicy.HasText(request.StudentSubmission.FinalAnswer)))
                return await PresentationFailureAsync(initialJob, attempt, worker, ct);
            fingerprint = AIAnalysisCheckpointStore.Fingerprint(request,
                (_aiService as IAIAnalysisProfile)?.AnalysisProfileVersion ?? AIAnalysisContract.SchemaVersion, context.Question.RowVersion);
            var cached = _checkpointStore == null ? null : await _checkpointStore.ReadAsync(attempt.CenterId, attempt.AttemptId, fingerprint, ct);
            checkpointHit = cached != null;
            using var usage = Platform.Operations.AiUsageCenter.Begin(attempt.CenterId);
            var providerRequest = AIResponseRepairPolicy.Resolve(initialJob.RetryCount, initialJob.LastErrorCode, initialJob.LastErrorMessage) is { } rule
                ? request with { ResponseRepairRule = rule } : request;
            response = cached ?? await _aiService.AnalyzeReasoningAsync(providerRequest, ct);
            new AnalyzeReasoningResponseValidator().Validate(request, response);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (AIAnalysisDeferredException deferred)
        {
            return await PresentationFailureAsync(initialJob, attempt, worker, ct, deferred);
        }
        catch (AIAnalysisInfrastructureException) { throw; }
        catch (Exception error)
        {
            _logger.LogWarning("Presentation analysis failed for attempt {AttemptId}; exception type {Type}.", attempt.AttemptId, error.GetType().Name);
            return await PresentationFailureAsync(initialJob, attempt, worker, ct, validation: error as AIAnalysisValidationException);
        }
        // Provider results survive a database retry without repeating a successful AI call.
        if (_checkpointStore != null && !checkpointHit && !await _checkpointStore.SaveAsync(initialJob, worker, fingerprint, response,
                _timeProvider.GetUtcNow().UtcDateTime, ct))
            return Result(initialJob.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.NotEligible);

        await using var tx = await _dbContext.Database.BeginTransactionAsync(ct);
        await StudentLockHelper.AcquireStudentLockAsync(_dbContext, attempt.CenterId, attempt.StudentId, ct);
        var job = await _dbContext.AIAnalysisJobs.SingleAsync(j => j.CenterId == attempt.CenterId && j.AnalysisJobId == initialJob.AnalysisJobId, ct);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (job.RowVersion != initialJob.RowVersion || !HasValidLease(job, worker, now))
            return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.NotEligible);
        if (!await RequestContextStillMatchesAsync(attempt.CenterId, attempt.QuestionId, context, ct))
        {
            _stateMachine.FailTerminal(job, now, "PRESENTATION_CONTEXT_CHANGED", "Nội dung câu hỏi đã thay đổi; chưa lưu điểm trình bày.");
            await _dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.FailedTerminal);
        }
        if (!await _dbContext.ReasoningAnalyses.AnyAsync(a => a.CenterId == attempt.CenterId && a.AttemptId == attempt.AttemptId, ct))
        {
            var analysis = _analysisBuilder.Build(attempt.CenterId, attempt.AttemptId, response, now, attempt.IsCorrect, attempt.ReasoningLanguage);
            if (ReasoningEvidencePolicy.ProviderFoundNoMethod(response)) analysis.ReasoningQuality = null;
            analysis.NeedsTeacherReview = false;
            analysis.FeedbackOrigin = "PresentationOnlyAI";
            analysis.ModelName = (_aiService as IAIAnalysisProvenance)?.ModelName;
            if (_aiService is IAIAnalysisProvenance provenance)
                analysis.Provider = provenance.ProviderName == "Groq" ? AnalysisProvider.Groq : AnalysisProvider.Gemini;
            analysis.AnalysisProfileVersion = (_aiService as IAIAnalysisProfile)?.AnalysisProfileVersion;
            // Advisory only: never invoke Twin completion, write evidence, or change the submitted answer's status/score.
            _dbContext.ReasoningAnalyses.Add(analysis);
        }
        if (_stateMachine.Complete(job, now) != AIAnalysisJobTransitionResult.Success)
            return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.NotEligible);
        var checkpoint = await _dbContext.AIAnalysisCheckpoints.SingleOrDefaultAsync(c => c.CenterId == attempt.CenterId && c.AttemptId == attempt.AttemptId, ct);
        if (checkpoint != null) _dbContext.AIAnalysisCheckpoints.Remove(checkpoint);
        await _dbContext.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.Completed);
    }

    private async Task<AIAnalysisJobProcessingResult> PresentationFailureAsync(AIAnalysisJob initialJob, Attempt attempt, string worker, CancellationToken ct,
        AIAnalysisDeferredException? deferred = null, AIAnalysisValidationException? validation = null)
    {
        var job = await _dbContext.AIAnalysisJobs.SingleAsync(j => j.CenterId == attempt.CenterId && j.AnalysisJobId == initialJob.AnalysisJobId, ct);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (job.RowVersion != initialJob.RowVersion || !HasValidLease(job, worker, now))
            return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.NotEligible);
        if (deferred != null)
        {
            Defer(job, now, deferred.RetryAfter, deferred.ErrorCode);
            await _dbContext.SaveChangesAsync(ct);
            return Result(job.AnalysisJobId, attempt.AttemptId, AIAnalysisJobProcessingOutcome.RetryScheduled);
        }
        var retry = _stateMachine.Retry(job, now, now.AddSeconds(30),
            validation?.ErrorCode ?? "PRESENTATION_AI_UNAVAILABLE",
            validation is null ? "Chưa chấm được phần trình bày." : $"Repair:{validation.ValidationRule}");
        if (retry == AIAnalysisJobTransitionResult.RetryExhausted)
            _stateMachine.FailTerminal(job, now, "PRESENTATION_AI_UNAVAILABLE", "Không lấy được điểm trình bày sau khi thử lại.");
        await _dbContext.SaveChangesAsync(ct);
        return Result(job.AnalysisJobId, attempt.AttemptId, retry == AIAnalysisJobTransitionResult.Success
            ? AIAnalysisJobProcessingOutcome.RetryScheduled : AIAnalysisJobProcessingOutcome.FailedTerminal);
    }
}
