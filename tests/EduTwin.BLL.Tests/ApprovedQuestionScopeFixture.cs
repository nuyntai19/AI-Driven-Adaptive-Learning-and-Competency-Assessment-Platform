using EduTwin.Contracts.KnowledgeGraph;
using EduTwin.DAL.KnowledgeGraph;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.Tests;

/// <summary>Explicit approved scope for relational fixtures that author questions.</summary>
internal static class ApprovedQuestionScopeFixture
{
    public static async Task PublishAsync(EduTwinDbContext db, Guid centerId, Guid subjectId, ulong topicId, byte gradeLevel = 10)
    {
        // Call before adding questions: database guards must remain enabled when they are inserted.
        await db.SaveChangesAsync();
        if (!await db.Subjects.AnyAsync(s => s.CenterId == centerId && s.SubjectId == subjectId))
            db.Subjects.Add(new Subject { CenterId = centerId, SubjectId = subjectId,
                SubjectCode = "FIXTURE", SubjectName = "Fixture subject", IsActive = true,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        if (!await db.KnowledgeNodes.AnyAsync(n => n.CenterId == centerId && n.NodeId == topicId))
            db.KnowledgeNodes.Add(new KnowledgeNode { CenterId = centerId, SubjectId = subjectId, NodeId = topicId,
                NodeCode = $"FIXTURE-{topicId}", NodeName = "Fixture topic", NodeType = NodeType.Topic,
                IsActive = true, EstimatedLearningMinutes = 20, ExamImportance = 50,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        var version = new KnowledgeGraphVersion { CenterId = centerId, SubjectId = subjectId,
            GraphVersionId = Guid.NewGuid(), GradeLevel = gradeLevel, Status = "Draft", IsCurrent = false };
        db.KnowledgeGraphVersions.Add(version);
        await db.SaveChangesAsync();
        db.KnowledgeNodeGrades.Add(new KnowledgeNodeGrade { CenterId = centerId,
            GraphVersionId = version.GraphVersionId, NodeId = topicId });
        await db.SaveChangesAsync();
        version.Status = "Published";
        version.IsCurrent = true;
        await db.SaveChangesAsync();
    }
}
