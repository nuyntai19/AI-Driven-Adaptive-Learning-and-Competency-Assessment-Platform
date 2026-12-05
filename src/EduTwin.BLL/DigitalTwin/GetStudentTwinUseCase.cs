using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using EduTwin.BLL.Dashboards;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.DigitalTwin;
using EduTwin.Contracts.KnowledgeGraph;
using EduTwin.DAL.Persistence;

namespace EduTwin.BLL.DigitalTwin;

public sealed class GetStudentTwinUseCase : IGetStudentTwinUseCase
{
    private readonly EduTwinDbContext _dbContext;
    private readonly ITenantContext _tenantContext;

    public GetStudentTwinUseCase(
        EduTwinDbContext dbContext,
        ITenantContext tenantContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
    }

    public async Task<StudentTwinResult> ExecuteAsync(Guid subjectId, Guid? classId, bool history, CancellationToken cancellationToken)
    {
        if (!_tenantContext.IsResolved ||
            !_tenantContext.CenterId.HasValue ||
            _tenantContext.CenterId.Value == Guid.Empty ||
            !_tenantContext.UserId.HasValue ||
            _tenantContext.UserId.Value == Guid.Empty)
        {
            return StudentTwinResult.NotFound();
        }

        var centerId = _tenantContext.CenterId.Value;
        var studentId = _tenantContext.UserId.Value;

        if (subjectId == Guid.Empty)
        {
            return StudentTwinResult.ValidationFailed();
        }

        var studentExists = await _dbContext.Students.AsNoTracking()
            .AnyAsync(s => s.CenterId == centerId && s.StudentId == studentId && !s.IsDeleted, cancellationToken);
        if (!studentExists)
        {
            return StudentTwinResult.NotFound();
        }

        var subjectExists = await _dbContext.Subjects.AsNoTracking()
            .AnyAsync(s => s.CenterId == centerId && s.SubjectId == subjectId && !s.IsDeleted, cancellationToken);
        if (!subjectExists)
        {
            return StudentTwinResult.NotFound();
        }

        // The twin accumulates per subject, but the profile shows only what the
        // class in view teaches: other grades' topics are not this class's work.
        var scope = await new StudentAcademicScopeReader(_dbContext)
            .ReadAsync(centerId, studentId, subjectId, classId, history, cancellationToken);
        if (scope is null)
        {
            return StudentTwinResult.NotFound();
        }

        // 1. Active topics for subject + student KnowledgeTwins
        var activeTopics = await _dbContext.KnowledgeNodes.AsNoTracking()
            .Where(n => n.CenterId == centerId && n.SubjectId == subjectId && n.NodeType == NodeType.Topic && n.IsActive && !n.IsDeleted)
            .OrderBy(n => n.OrderIndex)
            .Select(n => new { n.NodeId, n.NodeName })
            .ToListAsync(cancellationToken);
        activeTopics = activeTopics.Where(t => scope.TopicIds.Contains(t.NodeId)).ToList();

        var activeTopicIds = activeTopics.Select(t => t.NodeId).ToList();

        var twins = await _dbContext.KnowledgeTwins.AsNoTracking()
            .Where(kt => kt.CenterId == centerId &&
                         kt.StudentId == studentId &&
                         kt.SubjectId == subjectId &&
                         activeTopicIds.Contains(kt.TopicNodeId) &&
                         !kt.IsDeleted)
            .ToDictionaryAsync(kt => kt.TopicNodeId, cancellationToken);

        // Older fallbacks stored synthetic 70/30 values. Do not expose those
        // cached values as a measured reasoning score while retaining audit data.
        var fallbackAttempts = (await _dbContext.ReasoningAnalyses.AsNoTracking()
            .Where(a => a.CenterId == centerId && a.IsFallback && !a.OverrideReasoningQuality.HasValue &&
                _dbContext.Attempts.Any(at => at.CenterId == centerId && at.StudentId == studentId &&
                    at.Question.SubjectId == subjectId && at.AttemptId == a.AttemptId))
            .Select(a => a.AttemptId).ToListAsync(cancellationToken)).ToHashSet();

        var latestIds = twins.Values.Where(t => t.LastAttemptId.HasValue).Select(t => t.LastAttemptId!.Value).ToList();
        var uniqueAttempts = _dbContext.Attempts.AsNoTracking().Where(a => a.CenterId == centerId &&
            a.StudentId == studentId && a.AssignmentId != null && latestIds.Contains(a.AttemptId));
        var visibleAttempts = Assignments.ExamResultVisibility.WithVisibleResults(_dbContext, uniqueAttempts);
        var hiddenAttempts = latestIds.Count == 0 ? new HashSet<ulong>() : (await uniqueAttempts
            .Where(a => !visibleAttempts.Any(visible => visible.AttemptId == a.AttemptId))
            .Select(a => a.AttemptId).ToListAsync(cancellationToken)).ToHashSet();

        // The twin aggregate is only fed by the AI-analysis pipeline, which most learning-path
        // attempts never enter; without a fallback this page claims "not attempted" for topics
        // the student has graded attempts in (the capability map derives from attempts instead).
        // Mirror that fallback: twin values win when present, otherwise derive per-topic evidence
        // from the latest graded attempt per question.
        var attemptDerived = new Dictionary<ulong, (int Count, int Correct)>();
        if (!history)
        {
            var gradedAttempts = await Assignments.ExamResultVisibility.WithVisibleResults(_dbContext,
                _dbContext.Attempts.AsNoTracking()).Include(a => a.Question)
                .Where(a => a.CenterId == centerId && a.StudentId == studentId && !a.Skipped &&
                    a.IsCorrect != null && a.Question.SubjectId == subjectId)
                .ToListAsync(cancellationToken);
            if (gradedAttempts.Count > 0)
            {
                var gradedIds = gradedAttempts.Select(a => a.AttemptId).ToList();
                var overrides = await _dbContext.ReasoningAnalyses.AsNoTracking()
                    .Where(a => a.CenterId == centerId && gradedIds.Contains(a.AttemptId))
                    .ToDictionaryAsync(a => a.AttemptId, a => a.OverrideIsCorrect, cancellationToken);
                var nodeById = await _dbContext.KnowledgeNodes.AsNoTracking()
                    .Where(n => n.CenterId == centerId && n.SubjectId == subjectId && !n.IsDeleted)
                    .ToDictionaryAsync(n => n.NodeId, cancellationToken);
                ulong? TopicAncestor(ulong nodeId)
                {
                    var seen = new HashSet<ulong>();
                    var current = nodeId;
                    while (nodeById.TryGetValue(current, out var node) && seen.Add(current))
                    {
                        if (node.NodeType == NodeType.Topic) return current;
                        if (!node.ParentNodeId.HasValue) return null;
                        current = node.ParentNodeId.Value;
                    }
                    return null;
                }
                foreach (var latestPerQuestion in gradedAttempts.GroupBy(a => a.QuestionId)
                    .Select(g => g.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.AttemptId).First()))
                {
                    if (TopicAncestor(latestPerQuestion.Question.PrimaryTopicNodeId) is not { } topicId) continue;
                    var correct = (overrides.GetValueOrDefault(latestPerQuestion.AttemptId) ?? latestPerQuestion.IsCorrect) == true;
                    attemptDerived.TryGetValue(topicId, out var agg);
                    attemptDerived[topicId] = (agg.Count + 1, agg.Correct + (correct ? 1 : 0));
                }
            }
        }

        var topicDtos = activeTopics.Select(t =>
        {
            twins.TryGetValue(t.NodeId, out var kt);
            var hasDerived = attemptDerived.TryGetValue(t.NodeId, out var derived);
            var useFallback = (kt == null || kt.EvidenceCount == 0) && hasDerived && derived.Count > 0;
            return new TopicTwinNodeDto
            {
                TopicNodeId = t.NodeId.ToString(CultureInfo.InvariantCulture),
                TopicName = t.NodeName,
                MasteryPercentage = useFallback ? Math.Round(100m * derived.Correct / derived.Count, 1) : kt?.MasteryPercentage ?? 0m,
                EvidenceCount = useFallback ? (uint)derived.Count : kt?.EvidenceCount ?? 0u,
                LastReasoningQuality = kt?.LastAttemptId is { } last && (fallbackAttempts.Contains(last) || hiddenAttempts.Contains(last)) ? null : kt?.LastReasoningQuality,
                LastAttemptId = kt?.LastAttemptId is { } recent && !hiddenAttempts.Contains(recent) ? recent.ToString(CultureInfo.InvariantCulture) : null
            };
        }).ToList();

        var behaviorDto = await BehaviorTwinSummaryReader.ReadAsync(
            _dbContext, centerId, studentId, subjectId, cancellationToken);

        var resultDto = new StudentTwinDataDto
        {
            StudentId = studentId,
            SubjectId = subjectId,
            Topics = topicDtos,
            Behavior = behaviorDto
        };

        return StudentTwinResult.Success(resultDto);
    }
}
