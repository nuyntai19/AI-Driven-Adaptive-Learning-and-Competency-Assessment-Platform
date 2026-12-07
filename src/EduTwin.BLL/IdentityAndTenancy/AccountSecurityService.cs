using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.Organization;
using EduTwin.BLL.Platform;
using EduTwin.BLL.Seeding;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Platform;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.IdentityAndTenancy;

// The platform controller keeps its platform-only policy and service guard.
// Tenant self-service accepts no target user or center from the request.
public sealed class AccountSecurityService : PlatformMeService
{
    private readonly EduTwinDbContext db;
    private readonly ITenantContext tenant;
    private readonly TimeProvider clock;

    public AccountSecurityService(EduTwinDbContext db, ITenantContext tenant, IPasswordHasher<User> hasher, TimeProvider clock)
        : base(db, tenant, hasher, clock)
    {
        this.db = db ?? throw new ArgumentNullException(nameof(db));
        this.tenant = tenant ?? throw new ArgumentNullException(nameof(tenant));
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    protected override bool IsAuthorizedAccount(out Guid callerUserId)
    {
        callerUserId = Guid.Empty;
        if (!tenant.IsResolved || !tenant.UserId.HasValue || !tenant.CenterId.HasValue ||
            tenant.CenterId == Guid.Empty || tenant.CenterId == AuthorizationBootstrapper.ReservedPlatformCenterId ||
            !Enum.TryParse<UserRole>(tenant.Role, out var role) ||
            role is not (UserRole.Student or UserRole.Teacher or UserRole.CenterManager)) return false;
        callerUserId = tenant.UserId.Value;
        return true;
    }

    public async Task<PlatformResult<AccountContactDto>> UpdateOwnContactAsync(
        UpdateAccountContactRequest? request,
        string traceId,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthorizedAccount(out var callerUserId) ||
            !string.Equals(tenant.Role, nameof(UserRole.CenterManager), StringComparison.Ordinal) ||
            !tenant.CenterId.HasValue)
        {
            return PlatformResult<AccountContactDto>.Failure(
                ErrorCodes.ForbiddenResource,
                "Chỉ quản lý trung tâm mới có quyền tự cập nhật email và SĐT khôi phục. Học sinh và giáo viên vui lòng liên hệ quản lý trung tâm.");
        }

        if (request is null)
        {
            return PlatformResult<AccountContactDto>.Failure(
                ErrorCodes.ValidationFailed,
                "Dữ liệu liên hệ không hợp lệ.");
        }

        var (email, phone, error) = CenterContactPolicy.Normalize(request.Email, request.Phone, null, requireAll: false);
        if (error is not null)
        {
            return PlatformResult<AccountContactDto>.Failure(ErrorCodes.ValidationFailed, error);
        }

        if (string.IsNullOrEmpty(email))
        {
            return PlatformResult<AccountContactDto>.Failure(ErrorCodes.ValidationFailed, "Email khôi phục là bắt buộc.");
        }

        var centerId = tenant.CenterId.Value;
        var user = await db.Users.FirstOrDefaultAsync(
            u => u.UserId == callerUserId &&
                 u.CenterId == centerId &&
                 u.RoleName == UserRole.CenterManager &&
                 !u.IsDeleted &&
                 u.Status == UserStatus.Active,
            cancellationToken);

        if (user is null)
        {
            return PlatformResult<AccountContactDto>.Failure(
                ErrorCodes.ResourceNotFound,
                "Không tìm thấy hồ sơ quản lý trung tâm hợp lệ.");
        }

        var conflict = await CenterContactPolicy.Conflict(db, centerId, callerUserId, email, phone, cancellationToken);
        if (conflict is not null)
        {
            return PlatformResult<AccountContactDto>.Failure(ErrorCodes.DuplicateResource, conflict);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var hadEmail = !string.IsNullOrEmpty(user.Email);
        var hadPhone = !string.IsNullOrEmpty(user.Phone);

        user.Email = email;
        user.Phone = phone;
        user.UpdatedAt = now;
        user.UpdatedBy = callerUserId;

        var auditLog = new AuthorizationAuditLog
        {
            CenterId = user.CenterId,
            TargetCenterId = user.CenterId,
            ActorUserId = callerUserId,
            TargetUserId = callerUserId,
            TargetType = "User",
            TargetId = callerUserId.ToString("D"),
            ActionType = "CenterManagerContactUpdated",
            BeforeData = JsonSerializer.Serialize(new { HasEmail = hadEmail, HasPhone = hadPhone }),
            AfterData = JsonSerializer.Serialize(new { HasEmail = !string.IsNullOrEmpty(email), HasPhone = !string.IsNullOrEmpty(phone) }),
            Reason = "Center manager updated personal recovery contact information.",
            TraceId = string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N") : traceId,
            CreatedAt = now,
            CreatedBy = callerUserId
        };

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        db.AuthorizationAuditLogs.Add(auditLog);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return PlatformResult<AccountContactDto>.Failure(
                ErrorCodes.ConcurrencyConflict,
                "Dữ liệu người dùng đã bị thay đổi bởi thao tác khác.");
        }
        catch (DbUpdateException ex) when (IsDuplicateContactConstraint(ex))
        {
            return PlatformResult<AccountContactDto>.Failure(
                ErrorCodes.DuplicateResource,
                "Email hoặc SĐT đã được sử dụng cho một tài khoản khác trong trung tâm.");
        }

        return PlatformResult<AccountContactDto>.Success(new AccountContactDto
        {
            Email = user.Email,
            Phone = user.Phone,
            RowVersion = user.RowVersion.ToString(CultureInfo.InvariantCulture)
        });
    }

    private static bool IsDuplicateContactConstraint(DbUpdateException ex)
    {
        var mysql = (ex.GetBaseException() as MySql.Data.MySqlClient.MySqlException)
                    ?? (ex.InnerException as MySql.Data.MySqlClient.MySqlException);
        if (mysql?.Number == 1062)
        {
            return true;
        }

        var message = ex.GetBaseException()?.Message ?? ex.InnerException?.Message ?? string.Empty;
        return message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase)
            || message.Contains("ux_users_center_email", StringComparison.OrdinalIgnoreCase)
            || message.Contains("ux_users_center_phone", StringComparison.OrdinalIgnoreCase);
    }
}
