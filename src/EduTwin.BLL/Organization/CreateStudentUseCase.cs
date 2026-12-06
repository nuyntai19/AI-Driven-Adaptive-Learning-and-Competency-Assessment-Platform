using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.DigitalTwin;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EduTwin.BLL.Organization;

public class CreateStudentUseCase : ICreateStudentUseCase
{
    private readonly EduTwinDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CreateStudentUseCase> _logger;

    public CreateStudentUseCase(
        EduTwinDbContext dbContext,
        ITenantContext tenantContext,
        IPasswordHasher<User> passwordHasher,
        TimeProvider timeProvider,
        ILogger<CreateStudentUseCase> logger)
    {
        _dbContext = dbContext;
        _tenantContext = tenantContext;
        _passwordHasher = passwordHasher;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<CreateStudentResult> ExecuteAsync(CreateStudentRequest request, CancellationToken cancellationToken = default)
    {
        // 1. Validate request manually
        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Length > 100)
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        if (string.IsNullOrWhiteSpace(request.TemporaryPassword) || request.TemporaryPassword.Length < 12 || request.TemporaryPassword.Length > 200)
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Length > 200)
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        if (request.GradeLevel is < 10 or > 12)
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        if (request.ClassIds == null || request.ClassIds.Any(id => id == Guid.Empty) || request.ClassIds.Distinct().Count() != request.ClassIds.Count)
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        // 2. Validate tenant and role - fail closed
        if (!_tenantContext.IsResolved ||
            !_tenantContext.CenterId.HasValue || _tenantContext.CenterId.Value == Guid.Empty ||
            !_tenantContext.UserId.HasValue || _tenantContext.UserId.Value == Guid.Empty ||
            (!string.Equals(_tenantContext.Role, nameof(UserRole.Teacher), StringComparison.Ordinal) &&
             !string.Equals(_tenantContext.Role, nameof(UserRole.CenterManager), StringComparison.Ordinal)))
        {
            return CreateStudentResult.Failure(ErrorCodes.ResourceNotFound);
        }

        var centerId = _tenantContext.CenterId.Value;
        var actorId = _tenantContext.UserId.Value;
        var isTeacher = string.Equals(_tenantContext.Role, nameof(UserRole.Teacher), StringComparison.Ordinal);

        var center = await _dbContext.Centers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CenterId == centerId, cancellationToken);

        if (center == null || center.IsDeleted || center.Status != CenterStatus.Active)
            return CreateStudentResult.Failure(ErrorCodes.ResourceNotFound);

        // 3. Validate Classes
        List<Class> classes = new();
        if (request.ClassIds.Any())
        {
            classes = await _dbContext.Classes
                .Where(BuildClassIdFilter(request.ClassIds))
                .Where(c => c.CenterId == centerId && !c.IsDeleted && c.Status == ClassStatus.Active)
                .ToListAsync(cancellationToken);

            if (classes.Count != request.ClassIds.Count)
                return CreateStudentResult.Failure(ErrorCodes.ResourceNotFound);

            if (isTeacher && classes.Any(c => c.TeacherId != actorId))
                return CreateStudentResult.Failure(ErrorCodes.ResourceNotFound);

            if (classes.Any(c => c.LearningScope != ClassLearningScope.Current || !c.GradeLevel.HasValue || c.GradeLevel.Value != request.GradeLevel))
                return CreateStudentResult.Failure(ErrorCodes.ValidationFailed,
                    "Chỉ được tạo học sinh kèm lớp đã phân khối và cùng khối học sinh. Với ngoại lệ học khác khối, hãy tạo học sinh chưa gán lớp rồi thêm vào lớp bằng luồng ngoại lệ có lý do.");
        }

        // 4. Pre-check duplicate username in Center
        var isDuplicate = await _dbContext.Users.AnyAsync(u => u.CenterId == centerId && u.Username == request.Username, cancellationToken);
        if (isDuplicate)
            return CreateStudentResult.Failure(ErrorCodes.DuplicateResource);

        // 5. Create entities in transaction
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var studentId = Guid.NewGuid();

        var user = new User
        {
            UserId = studentId,
            CenterId = centerId,
            Username = request.Username,
            RoleName = UserRole.Student,
            Status = UserStatus.Active,
            AuthVersion = 1,
            MustChangePassword = true,
            DisplayName = request.FullName,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actorId,
            UpdatedBy = actorId
        };

        // Hash password
        user.PasswordHash = _passwordHasher.HashPassword(user, request.TemporaryPassword);

        var student = new Student
        {
            StudentId = studentId,
            CenterId = centerId,
            FullName = request.FullName,
            GradeLevel = (byte)request.GradeLevel,
            DateOfBirth = null,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actorId,
            UpdatedBy = actorId
        };

        var classStudents = classes.Select(c => new ClassStudent
        {
            ClassId = c.ClassId,
            StudentId = studentId,
            CenterId = centerId,
            Status = ClassStudentStatus.Active,
            GradeLevelAtEnrollment = (byte)request.GradeLevel,
            JoinedAt = now,
            CreatedBy = actorId
        }).ToList();

        var studentTwin = new StudentTwin
        {
            TwinId = Guid.NewGuid(),
            CenterId = centerId,
            StudentId = studentId,
            OverallMastery = 0,
            LastEvidenceAt = null,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actorId,
            UpdatedBy = actorId
        };

        if (!await NewAccountRoleProvisioning.AddAsync(_dbContext, user, actorId, now, cancellationToken))
            return CreateStudentResult.Failure(ErrorCodes.ValidationFailed);

        await using var transaction = _dbContext.Database.CurrentTransaction == null ? await _dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
        try
        {
            _dbContext.Users.Add(user);
            _dbContext.Students.Add(student);
            _dbContext.ClassStudents.AddRange(classStudents);
            _dbContext.StudentTwins.Add(studentTwin);

            foreach (var membership in classStudents)
                await Assignments.ClassExamEnrollment.StageAsync(_dbContext, centerId, membership.ClassId, new[] { student.StudentId }, now, cancellationToken, actorId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            if (transaction != null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (transaction != null) await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();

            // Re-check for duplicate username
            var stillDuplicate = await _dbContext.Users.AnyAsync(u => u.CenterId == centerId && u.Username == request.Username, cancellationToken);
            if (stillDuplicate)
                return CreateStudentResult.Failure(ErrorCodes.DuplicateResource);

            throw; // Unrelated DB update error
        }
        catch
        {
            if (transaction != null) await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        // Build Response
        var studentDto = new StudentDto
        {
            StudentId = studentId,
            Username = user.Username,
            FullName = student.FullName,
            GradeLevel = student.GradeLevel,
            Status = user.Status.ToString(),
            ActiveClassCount = classes.Count,
            RowVersion = student.RowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };

        return CreateStudentResult.Success(studentDto);
    }

    // The MySQL EF provider cannot map a parameterized Guid collection in IN.
    // Explicit Guid equalities remain server-side and retain the tenant filter.
    private static Expression<Func<Class, bool>> BuildClassIdFilter(IReadOnlyCollection<Guid> ids)
    {
        var parameter = Expression.Parameter(typeof(Class), "c");
        var property = Expression.Property(parameter, nameof(Class.ClassId));
        Expression body = Expression.Constant(false);
        foreach (var id in ids)
            body = Expression.OrElse(body, Expression.Equal(property, Expression.Constant(id)));
        return Expression.Lambda<Func<Class, bool>>(body, parameter);
    }
}
