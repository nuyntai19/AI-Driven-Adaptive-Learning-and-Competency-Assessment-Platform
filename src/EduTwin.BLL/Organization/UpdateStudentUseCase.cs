using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EduTwin.BLL.Organization;

public class UpdateStudentUseCase : IUpdateStudentUseCase
{
    private readonly EduTwinDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly IStudentOwnershipGuard _ownershipGuard;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UpdateStudentUseCase> _logger;

    public UpdateStudentUseCase(
        EduTwinDbContext dbContext,
        ITenantContext tenantContext,
        IStudentOwnershipGuard ownershipGuard,
        TimeProvider timeProvider,
        ILogger<UpdateStudentUseCase> logger)
    {
        _dbContext = dbContext;
        _tenantContext = tenantContext;
        _ownershipGuard = ownershipGuard;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<UpdateStudentResult> ExecuteAsync(Guid studentId, UpdateStudentRequest request, CancellationToken cancellationToken = default)
    {
        if (studentId == Guid.Empty)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        if (!_tenantContext.IsResolved || _tenantContext.CenterId == null || _tenantContext.CenterId == Guid.Empty || _tenantContext.UserId == null || _tenantContext.UserId == Guid.Empty)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        if (string.IsNullOrWhiteSpace(_tenantContext.Role))
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        if (_tenantContext.Role != nameof(UserRole.Teacher) && _tenantContext.Role != nameof(UserRole.CenterManager))
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        var centerExists = await _dbContext.Centers
            .AnyAsync(c => c.CenterId == _tenantContext.CenterId && c.Status == CenterStatus.Active, cancellationToken);

        if (!centerExists)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        var validationContext = new ValidationContext(request);
        var validationResults = new System.Collections.Generic.List<ValidationResult>();
        if (!Validator.TryValidateObject(request, validationContext, validationResults, true))
        {
            return UpdateStudentResult.Failure(ErrorCodes.ValidationFailed);
        }

        var ownershipDecision = await _ownershipGuard.CheckStudentAccessAsync(studentId, cancellationToken);
        switch (ownershipDecision)
        {
            case OwnershipDecision.Allowed:
                break;
            case OwnershipDecision.Forbidden:
                return UpdateStudentResult.Failure(ErrorCodes.ForbiddenResource);
            case OwnershipDecision.NotFound:
            default:
                return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        var student = await _dbContext.Students
            .Include(s => s.User)
            .FirstOrDefaultAsync(s =>
                s.StudentId == studentId &&
                s.CenterId == _tenantContext.CenterId.Value &&
                !s.IsDeleted &&
                s.User != null &&
                s.User.CenterId == _tenantContext.CenterId.Value &&
                !s.User.IsDeleted &&
                s.User.RoleName == UserRole.Student, cancellationToken);

        if (student == null)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        if (!ulong.TryParse(request.RowVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRowVersion) || parsedRowVersion == 0)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ValidationFailed);
        }

        if (student.RowVersion != parsedRowVersion)
        {
            return UpdateStudentResult.Failure(ErrorCodes.ConcurrencyConflict);
        }

        // Do not silently turn an existing grade-specific enrollment into a
        // mismatch. Legacy unclassified classes remain untouched for history.
        // Existing exceptions cannot authorize a different grade in perpetuity.
        if (student.GradeLevel != request.GradeLevel && await _dbContext.ClassStudents
            .Where(cs => cs.CenterId == _tenantContext.CenterId.Value && cs.StudentId == studentId &&
                cs.Status == ClassStudentStatus.Active && !cs.Class.IsDeleted &&
                cs.Class.Status == ClassStatus.Active && cs.Class.GradeLevel.HasValue &&
                cs.Class.GradeLevel.Value != request.GradeLevel)
            .AnyAsync(cancellationToken))
            return UpdateStudentResult.Failure(ErrorCodes.StudentGradeChangeBlocked,
                "Không thể đổi khối khi học sinh còn tham gia lớp đang hoạt động khác khối. Vào Lớp học, kết thúc ghi danh ở các lớp không phù hợp, rồi đổi khối và ghi danh vào lớp mới. Không xóa lớp hoặc bài làm cũ; lịch sử học tập được giữ nguyên.");

        _dbContext.Entry(student).Property(s => s.RowVersion).OriginalValue = parsedRowVersion;

        if (request.Contact is { } contact)
        {
            if (_tenantContext.Role != nameof(UserRole.CenterManager))
                return UpdateStudentResult.Failure(ErrorCodes.ForbiddenResource);
            var (email, phone, error) = CenterContactPolicy.Normalize(contact.Email, contact.Phone, contact.DateOfBirth);
            error ??= await CenterContactPolicy.Conflict(_dbContext, _tenantContext.CenterId, studentId, email, phone, cancellationToken);
            if (error != null) return UpdateStudentResult.Failure(ErrorCodes.ContactInvalid, error);
            student.User!.Email = email;
            student.User.Phone = phone;
            student.DateOfBirth = contact.DateOfBirth;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var actorId = _tenantContext.UserId.Value;

        student.User.DisplayName = request.FullName.Trim();
        student.User.Status = request.Status!.Value;
        student.User.UpdatedAt = now;
        student.User.UpdatedBy = actorId;

        student.FullName = request.FullName.Trim();
        student.GradeLevel = (byte)request.GradeLevel;
        student.UpdatedAt = now;
        student.UpdatedBy = actorId;
        OrganizationEditAudit.Stage(_dbContext, student.CenterId, actorId, "Student", student.StudentId, now);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Concurrency conflict on student {StudentId}", studentId);
            _dbContext.ChangeTracker.Clear();
            return UpdateStudentResult.Failure(ErrorCodes.ConcurrencyConflict);
        }

        catch (DbUpdateException ex) when (request.Contact != null && ex.InnerException?.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) == true)
        {
            _dbContext.ChangeTracker.Clear();
            return UpdateStudentResult.Failure(ErrorCodes.ContactInvalid, "Email hoặc số điện thoại đã được sử dụng trong trung tâm.");
        }

        var classCountQuery = _dbContext.ClassStudents
            .Include(cs => cs.Class)
            .Where(cs =>
                cs.StudentId == studentId &&
                cs.Status == ClassStudentStatus.Active &&
                cs.Class.CenterId == _tenantContext.CenterId.Value &&
                cs.Class.Status == ClassStatus.Active &&
                !cs.Class.IsDeleted);

        if (_tenantContext.Role == nameof(UserRole.Teacher))
        {
            classCountQuery = classCountQuery.Where(cs => cs.Class.TeacherId == _tenantContext.UserId.Value);
        }

        var activeClassCount = await classCountQuery.CountAsync(cancellationToken);

        var dto = new StudentDto
        {
            StudentId = student.StudentId,
            Username = student.User.Username,
            FullName = student.FullName,
            GradeLevel = student.GradeLevel,
            Status = student.User.Status.ToString(),
            ActiveClassCount = activeClassCount,
            RowVersion = student.RowVersion.ToString(CultureInfo.InvariantCulture)
        };

        return UpdateStudentResult.Success(dto);
    }
}
