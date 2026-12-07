using System.Globalization;
using System.Linq.Expressions;
using EduTwin.BLL.AssessmentAndReasoning.Evidence;
using EduTwin.BLL.AssessmentAndReasoning.Feedback;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Assignments;
using EduTwin.Contracts.CurriculumAndQuestions;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.AssessmentAndReasoning.ReviewQueue;

public sealed class ListTeacherReviewQueueUseCase : IListTeacherReviewQueueUseCase
{
    private readonly EduTwinDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly IClassOwnershipGuard _classOwnershipGuard;

    public ListTeacherReviewQueueUseCase(
        EduTwinDbContext dbContext,
        ITenantContext tenantContext,
        IClassOwnershipGuard classOwnershipGuard)
    {
        _dbContext = dbContext;
        _tenantContext = tenantContext;
        _classOwnershipGuard = classOwnershipGuard;
    }

    public async Task<ListTeacherReviewQueueResult> ExecuteAsync(
        TeacherReviewQueueQuery query,
        CancellationToken cancellationToken)
    {
        if (query is null || query.Page < 1 || query.PageSize is < 1 or > 100)
        {
            return ListTeacherReviewQueueResult.ValidationFailed();
        }

        if (!_tenantContext.IsResolved ||
            _tenantContext.CenterId is not { } centerId || centerId == Guid.Empty ||
            _tenantContext.UserId is not { } actorId || actorId == Guid.Empty)
        {
            return ListTeacherReviewQueueResult.NotFound();
        }

        var isTeacher = _tenantContext.Role == nameof(UserRole.Teacher);
        if (!isTeacher)
        {
            return ListTeacherReviewQueueResult.Forbidden();
        }

        if (!await _dbContext.Teachers.AsNoTracking().AnyAsync(
                teacher => teacher.CenterId == centerId && teacher.TeacherId == actorId,
                cancellationToken))
        {
            return ListTeacherReviewQueueResult.NotFound();
        }

        if (query.ClassId.HasValue)
        {
            if (query.ClassId.Value == Guid.Empty)
            {
                return ListTeacherReviewQueueResult.ValidationFailed();
            }

            var ownership = await _classOwnershipGuard.CheckClassAccessAsync(
                query.ClassId.Value,
                cancellationToken);
            if (ownership == OwnershipDecision.NotFound)
            {
                return ListTeacherReviewQueueResult.NotFound();
            }

            if (ownership != OwnershipDecision.Allowed)
            {
                return ListTeacherReviewQueueResult.Forbidden();
            }
        }

        var reviewItems = _dbContext.EvidenceAssessments
            .AsNoTracking()
            .Where(evidence =>
                evidence.CenterId == centerId &&
                !_dbContext.AssignmentQuestions.Any(aq =>
                    aq.CenterId == centerId &&
                    aq.AssignmentId == evidence.Attempt.AssignmentId!.Value &&
                    aq.QuestionId == evidence.Attempt.QuestionId &&
                    aq.IsVoided) &&
                (query.AssignmentId.HasValue || query.StudentId.HasValue || query.IncludeAllQuestions ||
                 evidence.RequiresTeacherReview || _dbContext.StudentAssignmentProgresses.Any(progress =>
                    progress.CenterId == centerId &&
                    progress.AssignmentId == evidence.Attempt.AssignmentId &&
                    progress.StudentId == evidence.Attempt.StudentId &&
                    progress.Status == ProgressStatus.Completed &&
                    progress.TeacherFinalReviewStatus == TeacherFinalReviewStatus.Pending &&
                    !progress.IsDeleted)) &&
                evidence.AnalysisId.HasValue &&
                evidence.Analysis != null &&
                evidence.AnalysisOverrideVersion == evidence.Analysis.OverrideVersion &&
                !_dbContext.EvidenceAssessments.Any(successor =>
                    successor.CenterId == centerId &&
                    successor.SupersedesAssessmentId == evidence.EvidenceAssessmentId) &&
                evidence.Attempt.AssignmentId.HasValue &&
                _dbContext.AssignmentTargets.Any(target =>
                    target.CenterId == centerId &&
                    target.AssignmentId == evidence.Attempt.AssignmentId.Value &&
                    target.StudentId == evidence.Attempt.StudentId &&
                    target.Assignment != null &&
                    target.Assignment.Class != null &&
                    (!isTeacher || target.Assignment.Class.TeacherId == actorId) &&
                    (!query.ClassId.HasValue || target.Assignment.ClassId == query.ClassId.Value)));

        if (query.AssignmentId.HasValue && query.AssignmentId.Value != Guid.Empty)
        {
            reviewItems = reviewItems.Where(evidence => evidence.Attempt.AssignmentId == query.AssignmentId.Value);
        }

        if (query.StudentId.HasValue && query.StudentId.Value != Guid.Empty)
        {
            reviewItems = reviewItems.Where(evidence => evidence.Attempt.StudentId == query.StudentId.Value);
        }

        if (query.FromDate.HasValue)
        {
            var fromUtc = query.FromDate.Value.ToUniversalTime();
            reviewItems = reviewItems.Where(evidence => evidence.Attempt.CreatedAt >= fromUtc);
        }

        if (query.ToDate.HasValue)
        {
            var toUtc = query.ToDate.Value.ToUniversalTime();
            reviewItems = reviewItems.Where(evidence => evidence.Attempt.CreatedAt <= toUtc);
        }

        var totalItems = await reviewItems.LongCountAsync(cancellationToken);
        var totalPages = totalItems == 0
            ? 0
            : checked((int)(1 + ((totalItems - 1) / query.PageSize)));
        var offset = ((long)query.Page - 1) * query.PageSize;

        if (offset > int.MaxValue || totalItems == 0)
        {
            return ListTeacherReviewQueueResult.Success(
                [], query.Page, query.PageSize, totalItems, totalPages);
        }

        // A student's question list is ordered by the published assignment, not
        // by mutable evidence timestamps. Keep chronological order in the queue.
        var orderedItems = TeacherReviewQueueOrdering.Apply(reviewItems, _dbContext, centerId,
            query.IncludeAllQuestions && query.AssignmentId.HasValue && query.StudentId.HasValue);
        var entities = await orderedItems
            .Skip((int)offset)
            .Take(query.PageSize)
            .Include(evidence => evidence.Analysis)
            .Include(evidence => evidence.Attempt)
                .ThenInclude(attempt => attempt.Student)
            .Include(evidence => evidence.Attempt)
                .ThenInclude(attempt => attempt.Question)
            .ToListAsync(cancellationToken);

        var attemptIds = entities.Select(e => e.AttemptId).Distinct().ToList();
        var rubricHistories = await WhereIn(_dbContext.TeacherReviewHistories.AsNoTracking()
            .Where(h => h.CenterId == centerId), h => h.AttemptId, attemptIds).ToListAsync(cancellationToken);
        var rubricByAnalysis = rubricHistories.GroupBy(h => h.AnalysisId).ToDictionary(g => g.Key,
            g => RubricGrade.Deserialize(g.OrderByDescending(h => h.OverrideVersion).ThenByDescending(h => h.HistoryId).First().RubricResultJson));
        var attachedAttemptIds = (await WhereIn(_dbContext.AttemptAttachments.AsNoTracking()
            .Where(a => a.CenterId == centerId), a => a.AttemptId, attemptIds)
            .Select(a => a.AttemptId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var reviewRequests = attemptIds.Count > 0
            ? await _dbContext.StudentReviewRequests
                .AsNoTracking()
                .Where(r => r.CenterId == centerId && attemptIds.Contains(r.AttemptId) && r.Status == StudentReviewRequestStatus.Pending)
                .ToDictionaryAsync(r => r.AttemptId, cancellationToken)
            : new Dictionary<ulong, StudentReviewRequest>();

        var assignmentIds = entities.Select(e => e.Attempt.AssignmentId!.Value).Distinct().ToList();
        var assignmentQuestions = await WhereIn(_dbContext.AssignmentQuestions.AsNoTracking()
            .Where(aq => aq.CenterId == centerId), aq => aq.AssignmentId, assignmentIds)
            .ToListAsync(cancellationToken);
        var questionOrder = assignmentQuestions.GroupBy(aq => aq.AssignmentId)
            .SelectMany(g => g.OrderBy(aq => aq.OrderIndex).ThenBy(aq => aq.QuestionId)
                .Select((aq, index) => new { aq.AssignmentId, aq.QuestionId, Number = (uint)(index + 1) }))
            .ToDictionary(aq => (aq.AssignmentId, aq.QuestionId), aq => aq.Number);
        var questionCounts = assignmentQuestions.GroupBy(aq => aq.AssignmentId).ToDictionary(g => g.Key, g => g.Count());
        var studentIds = entities.Select(e => e.Attempt.StudentId).Distinct().ToList();
        var progressQuery = _dbContext.StudentAssignmentProgresses
            .AsNoTracking()
            .Include(p => p.Assignment)
            .Where(p => p.CenterId == centerId && !p.IsDeleted);

        var progressRows = (assignmentIds.Count > 0 && studentIds.Count > 0)
            ? await WhereIn(WhereIn(progressQuery, p => p.AssignmentId, assignmentIds), p => p.StudentId, studentIds)
                .ToListAsync(cancellationToken)
            : [];
        var progressByAssignmentStudent = progressRows
            .GroupBy(p => (p.AssignmentId, p.StudentId))
            .ToDictionary(g => g.Key, g => g.First());

        var questionIds = entities.Select(e => e.Attempt.QuestionId).Distinct().ToList();
        var questionOptions = questionIds.Count > 0
            ? await _dbContext.QuestionOptions
                .AsNoTracking()
                .Where(o => o.CenterId == centerId && questionIds.Contains(o.QuestionId) && !o.IsDeleted)
                .OrderBy(o => o.OrderIndex)
                .ThenBy(o => o.OptionId)
                .ToListAsync(cancellationToken)
            : [];
        var optionsByQuestionId = questionOptions
            .GroupBy(o => o.QuestionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var data = entities.Select(evidence =>
        {
            var hasRequest = reviewRequests.TryGetValue(evidence.AttemptId, out var req);
            progressByAssignmentStudent.TryGetValue((evidence.Attempt.AssignmentId!.Value, evidence.Attempt.StudentId), out var progress);

            var qType = evidence.Attempt.Question.QuestionType;
            var qOpts = optionsByQuestionId.GetValueOrDefault(evidence.Attempt.QuestionId) ?? [];

            string resolvedFinalAnswer = evidence.Attempt.FinalAnswer;
            if (qType == QuestionType.MultipleChoice && qOpts.Count > 0)
            {
                var rawAnswer = evidence.Attempt.FinalAnswer?.Trim() ?? string.Empty;
                var matchedOpt = qOpts.FirstOrDefault(o =>
                    o.OptionId.ToString(CultureInfo.InvariantCulture) == rawAnswer ||
                    string.Equals(o.OptionLabel, rawAnswer, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(o.OptionText, rawAnswer, StringComparison.OrdinalIgnoreCase));

                if (matchedOpt != null)
                {
                    resolvedFinalAnswer = !string.IsNullOrWhiteSpace(matchedOpt.OptionText)
                        ? $"{matchedOpt.OptionLabel}. {matchedOpt.OptionText}"
                        : matchedOpt.OptionLabel;
                }
            }

            string? resolvedDisplayLatex = evidence.Attempt.AnswerDisplayLatex;
            if (qType == QuestionType.MultipleChoice)
            {
                var rawLatex = resolvedDisplayLatex?.Trim();
                if (string.IsNullOrWhiteSpace(rawLatex) ||
                    rawLatex == evidence.Attempt.FinalAnswer?.Trim() ||
                    qOpts.Any(o => o.OptionId.ToString(CultureInfo.InvariantCulture) == rawLatex ||
                                   string.Equals(o.OptionLabel, rawLatex, StringComparison.OrdinalIgnoreCase)))
                {
                    resolvedDisplayLatex = null;
                }
            }

            string? resolvedReasoning = evidence.Attempt.ReasoningText;
            if (qType == QuestionType.MultipleChoice && !string.IsNullOrWhiteSpace(resolvedReasoning))
            {
                var trimmedReasoning = resolvedReasoning.Trim();
                // Only sanitize if reasoning is purely an internal numeric option ID (e.g. "20006")
                if (long.TryParse(trimmedReasoning, out _) &&
                    trimmedReasoning.Length >= 4 &&
                    qOpts.Any(o => o.OptionId.ToString(CultureInfo.InvariantCulture) == trimmedReasoning))
                {
                    resolvedReasoning = null;
                }
            }

            var hasReasoningEvidence = ReasoningEvidencePolicy.HasEvidence(resolvedReasoning,
                attachedAttemptIds.Contains(evidence.AttemptId), qType, evidence.Attempt.FinalAnswer);
            var suppressUnsupportedReasoning = !evidence.Analysis!.IsFallback && !hasReasoningEvidence;

            return new TeacherReviewQueueItemDto
            {
                AttemptId = evidence.AttemptId.ToString(CultureInfo.InvariantCulture),
                AssignmentId = evidence.Attempt.AssignmentId.Value.ToString("D"),
                AssignmentTitle = progress?.Assignment?.Title ?? "Bài tập",
                StudentId = evidence.Attempt.StudentId.ToString("D").ToLowerInvariant(),
                StudentName = evidence.Attempt.Student.FullName,
                QuestionId = evidence.Attempt.QuestionId.ToString(CultureInfo.InvariantCulture),
                QuestionOrderIndex = questionOrder.TryGetValue((evidence.Attempt.AssignmentId.Value, evidence.Attempt.QuestionId), out var orderIndex) ? orderIndex : null,
                AssignmentQuestionCount = questionCounts.GetValueOrDefault(evidence.Attempt.AssignmentId.Value),
                SubjectId = evidence.Attempt.Question.SubjectId.ToString("D").ToLowerInvariant(),
                QuestionText = evidence.Attempt.Question.QuestionText,
                HasQuestionImage = evidence.Attempt.Question.HasImage,
                QuestionType = qType.ToString(),
                AttemptStatus = evidence.Attempt.Status.ToString(),
                AnswerEvaluationMode = evidence.Attempt.Question.AnswerEvaluationMode.ToString(),
                TeacherSolution = evidence.Attempt.Question.Solution,
                ExpectedReasoning = evidence.Attempt.Question.ExpectedReasoning,
                GradingCriteria = evidence.Attempt.Question.GradingCriteria,
                RubricGrade = rubricByAnalysis.GetValueOrDefault(evidence.AnalysisId!.Value),
                MethodDetected = hasReasoningEvidence ? evidence.Analysis!.MethodDetected : null,
                HasAttachment = attachedAttemptIds.Contains(evidence.AttemptId),
                AnalysisId = evidence.AnalysisId!.Value.ToString(CultureInfo.InvariantCulture),
                FinalAnswer = resolvedFinalAnswer,
                AnswerDisplayLatex = resolvedDisplayLatex,
                ReasoningText = resolvedReasoning,
                IsFallback = evidence.Analysis!.IsFallback,
                ReasoningQuality = hasReasoningEvidence ? EffectiveReasoningQuality.Resolve(evidence.Analysis) : evidence.Analysis.OverrideReasoningQuality,
                OriginalReasoningQuality = hasReasoningEvidence ? EffectiveReasoningQuality.Original(evidence.Analysis) : null,
                AnalysisFeedback = suppressUnsupportedReasoning ? ReasoningEvidencePolicy.MissingFeedback
                    : AnalysisFeedbackPresentation.Resolve(evidence.Analysis.FeedbackOrigin,
                    evidence.Analysis.Feedback, evidence.Analysis.OverrideIsCorrect ?? evidence.Attempt.IsCorrect),
                FeedbackOrigin = suppressUnsupportedReasoning ? "RuleBased" : evidence.Analysis.FeedbackOrigin,
                AiSolution = evidence.Analysis.AiSolution,
                SuggestedScore = AiProposalScorePolicy.Resolve(evidence.Analysis, evidence.Attempt.Question.ReasoningRequired, hasReasoningEvidence),
                SuggestedRubricGrade = AiProposalScorePolicy.RequiresZero(evidence.Analysis, evidence.Attempt.Question.ReasoningRequired, hasReasoningEvidence)
                    ? null : RubricGrade.Deserialize(evidence.Analysis.SuggestedRubricGradeJson),
                UsesAlternativeMethod = hasReasoningEvidence && evidence.Analysis.UsesAlternativeMethod,
                AnswerAssessment = evidence.Analysis.AnswerAssessment,
                AnalysisConfidence = hasReasoningEvidence ? evidence.Analysis.AnalysisConfidence : null,
                ErrorType = (evidence.Analysis.OverrideErrorType ?? evidence.Analysis.ErrorType).ToString(),
                Evidence = EvidenceProjectionMapper.Map(evidence),
                SubmittedAt = NormalizeUtc(evidence.Attempt.CreatedAt),
                HasStudentReviewRequest = hasRequest,
                StudentReviewReason = hasRequest ? req!.StudentComment : null,
                TeacherFinalReviewStatus = progress?.TeacherFinalReviewStatus.ToString() ?? "Pending",
                FinalReviewVersion = progress?.FinalReviewVersion ?? 0,
                CorrectAnswer = evidence.Attempt.Question.CorrectAnswer,
                MaxScore = evidence.Attempt.Question.MaxScore,
                AwardedScore = evidence.Analysis.OverrideAwardedScore ?? evidence.Attempt.AwardedScore,
                IsCorrect = evidence.Analysis.OverrideIsCorrect ?? evidence.Attempt.IsCorrect,
                HasTeacherOverride = evidence.Analysis.OverriddenAt.HasValue,
                OverrideAwardedScore = evidence.Analysis.OverrideAwardedScore,
                OverrideReason = evidence.Analysis.OverrideReason,
                TeacherFeedback = evidence.Analysis.OverrideFeedback,
                ReviewDecision = evidence.Analysis.ReviewDecision,
                OverrideVersion = evidence.Analysis.OverrideVersion,
                Options = qOpts.Select(o => new TeacherReviewQuestionOptionDto
                {
                    OptionId = o.OptionId.ToString(CultureInfo.InvariantCulture),
                    OptionLabel = o.OptionLabel,
                    OptionText = o.OptionText,
                    IsCorrect = o.IsCorrect
                }).ToList()
            };
        }).ToList();

        return ListTeacherReviewQueueResult.Success(
            data, query.Page, query.PageSize, totalItems, totalPages);
    }

    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private static IQueryable<T> WhereIn<T, TKey>(
        IQueryable<T> query,
        Expression<Func<T, TKey>> keySelector,
        IEnumerable<TKey> keys)
    {
        var keyList = keys as IReadOnlyCollection<TKey> ?? keys.ToList();
        if (keyList.Count == 0)
        {
            return query.Where(_ => false);
        }

        var parameter = keySelector.Parameters[0];
        var propertyAccess = keySelector.Body;

        Expression? body = null;
        foreach (var key in keyList)
        {
            var constant = Expression.Constant(key, typeof(TKey));
            var equal = Expression.Equal(propertyAccess, constant);
            body = body == null ? equal : Expression.OrElse(body, equal);
        }

        return query.Where(Expression.Lambda<Func<T, bool>>(body!, parameter));
    }
}
