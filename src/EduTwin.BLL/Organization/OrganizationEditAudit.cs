using EduTwin.DAL.Persistence;

namespace EduTwin.BLL.Organization;

public static class OrganizationEditAudit
{
    // Stage only identifiers, never the request body (contacts and credentials are private).
    // The caller's SaveChanges commits the edit and its audit record together.
    public static void Stage(EduTwinDbContext db, Guid center, Guid actor, string kind, Guid id, DateTime at)
    {
        db.AuthorizationAuditLogs.Add(new() {
            CenterId = center, ActorUserId = actor, CreatedBy = actor, CreatedAt = at,
            ActionType = kind + "Updated", TargetType = kind, TargetId = id.ToString("D"),
            TargetUserId = kind is "Student" or "Teacher" ? id : null,
            Reason = "Cập nhật thông tin.", TraceId = System.Diagnostics.Activity.Current?.Id ?? Guid.NewGuid().ToString("N")
        });
    }
}
