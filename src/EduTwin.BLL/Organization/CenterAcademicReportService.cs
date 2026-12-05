using System.Data;
using EduTwin.BLL.Assignments;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.Assignments;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.Organization;

public sealed class CenterAcademicReportService(EduTwinDbContext db, ITenantContext tenant,
    IAssignmentResultCalculator calculator, TimeProvider clock)
{
    public async Task<CenterAcademicReportDto?> ExecuteAsync(CenterAcademicReportQuery filter, CancellationToken ct)
    {
        // Never accept a center ID from the client, or allow a teacher to turn
        // their class-scoped read permissions into center-wide reporting.
        if (!tenant.IsResolved || tenant.Role != "CenterManager" || tenant.CenterId is not Guid center)
            return null;
        if (filter.GradeLevel is < 10 or > 12 || filter.From > filter.Until || filter.AcademicYear?.Length > 50)
            throw new ArgumentException("Khoảng ngày hoặc khối lớp không hợp lệ.");
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct) : null;
        var centerName = await db.Centers.AsNoTracking().Where(c => c.CenterId == center && !c.IsDeleted && c.Status == CenterStatus.Active)
            .Select(c => c.CenterName).SingleOrDefaultAsync(ct);
        if (centerName == null) return null;
        var classes = db.Classes.AsNoTracking().Where(c => c.CenterId == center && !c.IsDeleted);
        if (!string.IsNullOrWhiteSpace(filter.AcademicYear)) classes = classes.Where(c => c.AcademicYear == filter.AcademicYear);
        if (filter.SubjectId.HasValue) classes = classes.Where(c => c.SubjectId == filter.SubjectId);
        if (filter.ClassId.HasValue) classes = classes.Where(c => c.ClassId == filter.ClassId);
        if (filter.GradeLevel.HasValue) classes = classes.Where(c => c.GradeLevel == filter.GradeLevel);
        var report = new CenterAcademicReportDto { CenterName = centerName, GeneratedAt = clock.GetUtcNow().UtcDateTime };
        report.Classes = await classes.OrderBy(c => c.ClassName).ThenBy(c => c.ClassId).Select(c => new CenterReportClassDto {
            ClassId = c.ClassId, ClassName = c.ClassName, SubjectId = c.SubjectId, SubjectName = c.Subject.SubjectName,
            AcademicYear = c.AcademicYear, GradeLevel = c.GradeLevel, Status = c.Status.ToString()
        }).ToListAsync(ct);
        // Join subqueries stay in SQL; no N+1 query per class/student.
        var assignments = db.Assignments.AsNoTracking().Where(a => a.CenterId == center && !a.IsDeleted && a.Status != AssignmentStatus.Draft &&
            classes.Any(c => c.ClassId == a.ClassId));
        // Use a consistent grading-period date, not whichever date happens to
        // exist on each student's submission. Until is inclusive in UTC.
        if (filter.From.HasValue) {
            var from = filter.From.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            assignments = assignments.Where(a => (a.ExamAt ?? a.DueAt ?? a.PublishedAt) >= from);
        }
        if (filter.Until.HasValue) {
            var until = filter.Until.Value.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            assignments = assignments.Where(a => (a.ExamAt ?? a.DueAt ?? a.PublishedAt) <= until);
        }
        var assignmentRows = await assignments.Select(a => new { a.AssignmentId, a.ClassId, a.DueAt }).ToListAsync(ct);
        var targets = await db.AssignmentTargets.AsNoTracking().Where(t => t.CenterId == center && assignments.Any(a => a.AssignmentId == t.AssignmentId))
            .Select(t => new { t.StudentId, t.AssignmentId }).Distinct().ToListAsync(ct);
        var memberships = await db.ClassStudents.AsNoTracking().Where(m => m.CenterId == center && m.Status == ClassStudentStatus.Active && classes.Any(c => c.ClassId == m.ClassId))
            .Select(m => new { m.ClassId, m.StudentId }).ToListAsync(ct);
        var students = await db.Students.AsNoTracking().Where(s => s.CenterId == center && !s.IsDeleted && !s.User.IsDeleted &&
            (db.ClassStudents.Any(m => m.CenterId == center && m.StudentId == s.StudentId && m.Status == ClassStudentStatus.Active && classes.Any(c => c.ClassId == m.ClassId)) ||
             db.AssignmentTargets.Any(t => t.CenterId == center && t.StudentId == s.StudentId && assignments.Any(a => a.AssignmentId == t.AssignmentId))))
            .Select(s => new { s.StudentId, s.FullName, s.User.Username }).ToListAsync(ct);
        var scores = await calculator.CalculateForRosterAsync(center, students.Select(s => s.StudentId).ToArray(), assignmentRows.Select(a => a.AssignmentId).ToArray(), ct);
        var progress = await db.StudentAssignmentProgresses.AsNoTracking().Where(p => p.CenterId == center && !p.IsDeleted && assignments.Any(a => a.AssignmentId == p.AssignmentId))
            .Select(p => new { p.StudentId, p.AssignmentId, p.Status }).ToListAsync(ct);
        var progressMap = progress.ToDictionary(p => (p.StudentId, p.AssignmentId));
        var assignmentMap = assignmentRows.ToDictionary(a => a.AssignmentId);
        var studentMap = students.ToDictionary(s => s.StudentId);
        var rows = new Dictionary<(Guid, Guid), CenterReportStudentDto>();
        CenterReportStudentDto Row(Guid classId, Guid studentId) {
            var key = (classId, studentId);
            if (!rows.TryGetValue(key, out var row)) {
                var student = studentMap[studentId];
                rows[key] = row = new() { ClassId = classId, StudentId = studentId, FullName = student.FullName, Username = student.Username };
            }
            return row;
        }
        foreach (var m in memberships.Where(m => studentMap.ContainsKey(m.StudentId))) Row(m.ClassId, m.StudentId);
        foreach (var target in targets.Where(t => studentMap.ContainsKey(t.StudentId))) {
            var a = assignmentMap[target.AssignmentId];
            var row = Row(a.ClassId, target.StudentId);
            row.Assigned++;
            var done = progressMap.GetValueOrDefault((target.StudentId, a.AssignmentId))?.Status == ProgressStatus.Completed;
            if (done) row.Submitted++;
            else if (a.DueAt < report.GeneratedAt) row.Overdue++;
            if (scores.TryGetValue((target.StudentId, a.AssignmentId), out var score) && score.ResultStatus == "Final" && score.InternalAwardedScore.HasValue) {
                row.FinalCount++; row.FinalScoreTotal += score.InternalAwardedScore.Value;
            }
        }
        report.Students = rows.Values.OrderBy(s => s.FullName).ThenBy(s => s.StudentId).ToList();
        foreach (var c in report.Classes) {
            c.StudentCount = memberships.Where(m => m.ClassId == c.ClassId && studentMap.ContainsKey(m.StudentId)).Select(m => m.StudentId).Distinct().Count();
            c.AssignmentCount = assignmentRows.Count(a => a.ClassId == c.ClassId);
        }
        if (tx != null) await tx.CommitAsync(ct);
        return report;
    }
}
