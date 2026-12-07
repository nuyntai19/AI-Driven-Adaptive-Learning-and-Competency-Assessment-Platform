using System;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.Organization;
using EduTwin.BLL.Seeding;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.IdentityAndTenancy;

public sealed record PasswordRecoveryActionResult(
    bool IsSuccess,
    int StatusCode,
    string? ErrorCode,
    string Message);

public interface IPasswordRecoveryService
{
    Task<PasswordRecoveryActionResult> RequestRecoveryAsync(
        ForgotPasswordRequest request,
        string traceId,
        CancellationToken cancellationToken = default);

    Task<LoginResult> ConfirmRecoveryAsync(
        ConfirmPasswordRecoveryRequest request,
        string? clientIp,
        string traceId,
        CancellationToken cancellationToken = default);

    Task<PasswordRecoveryActionResult> CompleteRecoveryPasswordAsync(
        CompletePasswordRecoveryRequest request,
        bool isRecoverySession,
        string traceId,
        CancellationToken cancellationToken = default);
}

public sealed class PasswordRecoveryService : IPasswordRecoveryService
{
    public const string PlatformCenterCode = "PLATFORM";
    public static readonly TimeSpan RecoveryLinkLifetime = TimeSpan.FromMinutes(15);

    private const string GenericRequestSuccessMessage =
        "Nếu mã trung tâm và email khớp với tài khoản đang hoạt động, chúng tôi đã gửi liên kết xác nhận tới email của bạn. Vui lòng kiểm tra hộp thư (kể cả mục Spam).";

    private readonly EduTwinDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly IBackgroundTenantScopeFactory _scopeFactory;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRefreshTokenCodec _refreshTokenCodec;
    private readonly IAuthorizationSnapshotReader _authorizationSnapshotReader;
    private readonly IPasswordRecoveryTokenProtector _tokenProtector;
    private readonly IEmailSender _emailSender;
    private readonly TimeProvider _timeProvider;

    public PasswordRecoveryService(
        EduTwinDbContext dbContext,
        ITenantContext tenantContext,
        IBackgroundTenantScopeFactory scopeFactory,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        IRefreshTokenCodec refreshTokenCodec,
        IAuthorizationSnapshotReader authorizationSnapshotReader,
        IPasswordRecoveryTokenProtector tokenProtector,
        IEmailSender emailSender,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _jwtTokenGenerator = jwtTokenGenerator ?? throw new ArgumentNullException(nameof(jwtTokenGenerator));
        _refreshTokenCodec = refreshTokenCodec ?? throw new ArgumentNullException(nameof(refreshTokenCodec));
        _authorizationSnapshotReader = authorizationSnapshotReader ?? throw new ArgumentNullException(nameof(authorizationSnapshotReader));
        _tokenProtector = tokenProtector ?? throw new ArgumentNullException(nameof(tokenProtector));
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<PasswordRecoveryActionResult> RequestRecoveryAsync(
        ForgotPasswordRequest request,
        string traceId,
        CancellationToken cancellationToken = default)
    {
        var centerCode = request?.CenterCode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(centerCode) || centerCode.Length > 50)
        {
            return new(false, 400, ErrorCodes.ValidationFailed, "Vui lòng nhập mã trung tâm hợp lệ.");
        }

        var (normalizedEmail, _, emailError) = CenterContactPolicy.Normalize(request?.Email, null, null, requireAll: false);
        if (string.IsNullOrEmpty(normalizedEmail) || emailError is not null)
        {
            return new(false, 400, ErrorCodes.ValidationFailed, "Vui lòng nhập địa chỉ email hợp lệ.");
        }

        // Never expose or recover the isolated PLATFORM tenant via center forgot-password.
        if (string.Equals(centerCode, PlatformCenterCode, StringComparison.OrdinalIgnoreCase))
        {
            return new(true, 200, null, GenericRequestSuccessMessage);
        }

        var center = await _dbContext.Centers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.CenterCode == centerCode &&
                     !c.IsDeleted &&
                     c.Status == CenterStatus.Active &&
                     c.CenterId != AuthorizationBootstrapper.ReservedPlatformCenterId,
                cancellationToken);

        if (center is null)
        {
            return new(true, 200, null, GenericRequestSuccessMessage);
        }

        using var scope = _scopeFactory.BeginScope(center.CenterId);

        var user = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                u => u.CenterId == center.CenterId &&
                     u.Email == normalizedEmail &&
                     !u.IsDeleted &&
                     u.Status == UserStatus.Active &&
                     u.RoleName != UserRole.PlatformAdmin,
                cancellationToken);

        if (user is null)
        {
            return new(true, 200, null, GenericRequestSuccessMessage);
        }

        if (!_emailSender.IsEnabled)
        {
            return new(
                false,
                503,
                "EMAIL_SERVICE_UNAVAILABLE",
                "Hệ thống gửi email hiện chưa được kích hoạt. Vui lòng liên hệ quản lý trung tâm để được cấp lại mật khẩu.");
        }

        var payload = new PasswordRecoveryTokenPayload(
            CenterId: center.CenterId,
            UserId: user.UserId,
            AuthVersion: user.AuthVersion,
            PasswordHashFingerprint: ComputePasswordHashFingerprint(user.PasswordHash),
            Nonce: RandomNumberGenerator.GetHexString(16));

        var protectedToken = _tokenProtector.Protect(payload, RecoveryLinkLifetime);
        var confirmUrl = $"{_emailSender.PublicWebBaseUrl}/xac-nhan-khoi-phuc?token={Uri.EscapeDataString(protectedToken)}";

        var (subject, htmlBody, plainTextBody) = BuildRecoveryEmail(center.CenterName, user.DisplayName, user.Username, confirmUrl);

        try
        {
            await _emailSender.SendAsync(normalizedEmail, subject, htmlBody, plainTextBody, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(
                false,
                503,
                "EMAIL_DELIVERY_FAILED",
                "Không thể gửi email xác nhận lúc này. Vui lòng thử lại sau ít phút hoặc liên hệ quản lý trung tâm.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        _dbContext.AuthorizationAuditLogs.Add(new AuthorizationAuditLog
        {
            CenterId = center.CenterId,
            TargetCenterId = center.CenterId,
            ActorUserId = user.UserId,
            TargetUserId = null,
            TargetType = "User",
            TargetId = user.UserId.ToString("D"),
            ActionType = "PasswordRecoveryRequested",
            BeforeData = null,
            AfterData = JsonSerializer.Serialize(new { AuthVersion = user.AuthVersion, ExpiresMinutes = (int)RecoveryLinkLifetime.TotalMinutes }),
            Reason = "Account owner requested password recovery email link.",
            TraceId = string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N") : traceId,
            CreatedAt = now,
            CreatedBy = user.UserId
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new(true, 200, null, GenericRequestSuccessMessage);
    }

    public async Task<LoginResult> ConfirmRecoveryAsync(
        ConfirmPasswordRecoveryRequest request,
        string? clientIp,
        string traceId,
        CancellationToken cancellationToken = default)
    {
        var token = request?.Token?.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        var payload = _tokenProtector.Unprotect(token);
        if (payload is null ||
            payload.CenterId == Guid.Empty ||
            payload.UserId == Guid.Empty ||
            payload.CenterId == AuthorizationBootstrapper.ReservedPlatformCenterId)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        var center = await _dbContext.Centers
            .FirstOrDefaultAsync(
                c => c.CenterId == payload.CenterId &&
                     !c.IsDeleted &&
                     c.CenterId != AuthorizationBootstrapper.ReservedPlatformCenterId,
                cancellationToken);

        if (center is null)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        if (center.Status != CenterStatus.Active)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.AuthUserDisabled };
        }

        using var scope = _scopeFactory.BeginScope(center.CenterId);

        var user = await _dbContext.Users
            .FirstOrDefaultAsync(
                u => u.CenterId == center.CenterId &&
                     u.UserId == payload.UserId &&
                     !u.IsDeleted &&
                     u.RoleName != UserRole.PlatformAdmin,
                cancellationToken);

        if (user is null)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        if (user.Status != UserStatus.Active)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.AuthUserDisabled };
        }

        // Single-use & binding enforcement: confirming bumps AuthVersion, invalidating any replay.
        if (user.AuthVersion != payload.AuthVersion ||
            !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(ComputePasswordHashFingerprint(user.PasswordHash)),
                Encoding.UTF8.GetBytes(payload.PasswordHashFingerprint)))
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var activeTokens = await _dbContext.RefreshTokens
            .Where(rt => rt.CenterId == center.CenterId && rt.UserId == user.UserId && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var existing in activeTokens)
        {
            existing.RevokedAt = now;
            existing.RevokeReason = "Password recovery link confirmed.";
        }

        user.AuthVersion++;
        user.RowVersion++;
        user.MustChangePassword = true;
        user.LastLoginAt = now;
        user.UpdatedAt = now;
        user.UpdatedBy = user.UserId;

        var rawRefreshToken = _refreshTokenCodec.GenerateRawToken();
        var refreshTokenHash = _refreshTokenCodec.HashToken(rawRefreshToken);
        var refreshToken = new RefreshToken
        {
            UserId = user.UserId,
            TokenHash = refreshTokenHash,
            ExpiresAt = now.AddMinutes(15),
            CenterId = center.CenterId,
            CreatedAt = now,
            CreatedBy = user.UserId,
            CreatedByIp = clientIp
        };
        _dbContext.RefreshTokens.Add(refreshToken);

        _dbContext.AuthorizationAuditLogs.Add(new AuthorizationAuditLog
        {
            CenterId = center.CenterId,
            TargetCenterId = center.CenterId,
            ActorUserId = user.UserId,
            TargetUserId = null,
            TargetType = "User",
            TargetId = user.UserId.ToString("D"),
            ActionType = "PasswordRecoveryConfirmed",
            BeforeData = null,
            AfterData = JsonSerializer.Serialize(new { AuthVersion = user.AuthVersion, RevokedTokenCount = activeTokens.Count }),
            Reason = "Account owner confirmed password recovery email link and entered forced password reset session.",
            TraceId = string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N") : traceId,
            CreatedAt = now,
            CreatedBy = user.UserId
        });

        var authorization = await _authorizationSnapshotReader.ReadForUserAsync(user.UserId, cancellationToken);
        var accessToken = _jwtTokenGenerator.GeneratePasswordRecoveryToken(user, center.CenterId);

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return new LoginResult { IsSuccess = false, ErrorCode = ErrorCodes.ValidationFailed };
        }

        return new LoginResult
        {
            IsSuccess = true,
            Data = new LoginDataDto
            {
                AccessToken = accessToken,
                User = new UserDto
                {
                    UserId = user.UserId.ToString("D").ToLowerInvariant(),
                    CenterId = center.CenterId.ToString("D").ToLowerInvariant(),
                    CenterName = center.CenterName,
                    Username = user.Username,
                    DisplayName = user.DisplayName,
                    AccountType = user.RoleName.ToString(),
                    Role = user.RoleName.ToString(),
                    Roles = authorization.Roles,
                    MustChangePassword = true,
                    PasswordRecovery = true,
                    Permissions = authorization.Permissions,
                    AuthorizationVersion = user.AuthVersion
                }
            },
            RawRefreshToken = rawRefreshToken,
            RefreshTokenExpiresAt = refreshToken.ExpiresAt
        };
    }

    public async Task<PasswordRecoveryActionResult> CompleteRecoveryPasswordAsync(
        CompletePasswordRecoveryRequest request,
        bool isRecoverySession,
        string traceId,
        CancellationToken cancellationToken = default)
    {
        if (!_tenantContext.IsResolved ||
            !_tenantContext.UserId.HasValue ||
            !_tenantContext.CenterId.HasValue ||
            _tenantContext.CenterId == Guid.Empty ||
            _tenantContext.CenterId == AuthorizationBootstrapper.ReservedPlatformCenterId ||
            !Enum.TryParse<UserRole>(_tenantContext.Role, out var callerRole) ||
            callerRole is not (UserRole.Student or UserRole.Teacher or UserRole.CenterManager))
        {
            return new(false, 403, ErrorCodes.ForbiddenResource, "Tài khoản không được phép thực hiện khôi phục mật khẩu tại đây.");
        }

        if (!isRecoverySession)
        {
            return new(false, 403, ErrorCodes.ForbiddenResource, "Phiên hiện tại không thuộc luồng xác nhận khôi phục mật khẩu.");
        }

        if (string.IsNullOrWhiteSpace(request?.NewPassword) || request.NewPassword.Length < 12 || request.NewPassword.Length > 200)
        {
            return new(false, 400, ErrorCodes.ValidationFailed, "Mật khẩu mới phải có từ 12 đến 200 ký tự.");
        }

        if (!string.Equals(request.NewPassword, request.ConfirmPassword, StringComparison.Ordinal))
        {
            return new(false, 400, ErrorCodes.ValidationFailed, "Xác nhận mật khẩu mới không khớp.");
        }

        var callerUserId = _tenantContext.UserId.Value;
        var centerId = _tenantContext.CenterId.Value;

        var user = await _dbContext.Users
            .FirstOrDefaultAsync(
                u => u.CenterId == centerId &&
                     u.UserId == callerUserId &&
                     u.RoleName == callerRole &&
                     !u.IsDeleted &&
                     u.Status == UserStatus.Active,
                cancellationToken);

        if (user is null)
        {
            return new(false, 404, ErrorCodes.ResourceNotFound, "Không tìm thấy tài khoản hợp lệ.");
        }

        if (!user.MustChangePassword)
        {
            return new(false, 403, ErrorCodes.ForbiddenResource, "Phiên đặt lại mật khẩu đã hoàn tất hoặc không còn hiệu lực.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;
        user.AuthVersion++;
        user.RowVersion++;
        user.UpdatedAt = now;
        user.UpdatedBy = callerUserId;

        var activeTokens = await _dbContext.RefreshTokens
            .Where(rt => rt.CenterId == centerId && rt.UserId == callerUserId && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            token.RevokeReason = "Password reset completed via email recovery.";
        }

        _dbContext.AuthorizationAuditLogs.Add(new AuthorizationAuditLog
        {
            CenterId = centerId,
            TargetCenterId = centerId,
            ActorUserId = callerUserId,
            TargetUserId = null,
            TargetType = "User",
            TargetId = callerUserId.ToString("D"),
            ActionType = $"{user.RoleName}PasswordRecovered",
            BeforeData = null,
            AfterData = JsonSerializer.Serialize(new { AuthVersion = user.AuthVersion, RevokedTokenCount = activeTokens.Count }),
            Reason = "Account owner completed password reset after email confirmation.",
            TraceId = string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N") : traceId,
            CreatedAt = now,
            CreatedBy = callerUserId
        });

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(false, 409, ErrorCodes.ConcurrencyConflict, "Dữ liệu tài khoản vừa được cập nhật. Vui lòng thử lại.");
        }

        return new(true, 200, null, "Đã đặt lại mật khẩu thành công. Vui lòng đăng nhập lại bằng mật khẩu mới.");
    }

    private static string ComputePasswordHashFingerprint(string passwordHash)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash ?? string.Empty));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private static (string Subject, string HtmlBody, string PlainTextBody) BuildRecoveryEmail(
        string centerName,
        string displayName,
        string username,
        string confirmUrl)
    {
        var safeCenter = WebUtility.HtmlEncode(centerName);
        var safeName = WebUtility.HtmlEncode(displayName);
        var safeUsername = WebUtility.HtmlEncode(username);
        var safeUrl = WebUtility.HtmlEncode(confirmUrl);

        var subject = "[EduTwin] Xác nhận khôi phục mật khẩu tài khoản";
        var plainText =
            $"Xin chào {displayName},\n\n" +
            $"Hệ thống EduTwin vừa nhận được yêu cầu khôi phục mật khẩu cho tài khoản '{username}' tại trung tâm '{centerName}'.\n\n" +
            $"Nhấn vào liên kết dưới đây để xác nhận, đăng nhập vào hệ thống và đặt lại mật khẩu mới (có hiệu lực trong 15 phút, chỉ dùng 1 lần):\n" +
            $"{confirmUrl}\n\n" +
            "Nếu bạn không yêu cầu thao tác này, hãy bỏ qua email này. Mật khẩu hiện tại của bạn vẫn được giữ nguyên.";

        var html = $"""
            <!DOCTYPE html>
            <html lang="vi">
            <body style="margin:0;padding:24px;background:#f8f5f0;font-family:Arial,Helvetica,sans-serif;color:#15110e;">
              <div style="max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #eee7dc;border-radius:16px;padding:28px;">
                <div style="font-size:20px;font-weight:800;color:#cb1c01;margin-bottom:16px;">EduTwin</div>
                <h2 style="margin:0 0 12px;font-size:18px;color:#15110e;">Xác nhận khôi phục mật khẩu</h2>
                <p style="margin:0 0 12px;line-height:1.6;font-size:14px;">Xin chào <strong>{safeName}</strong>,</p>
                <p style="margin:0 0 16px;line-height:1.6;font-size:14px;">
                  Chúng tôi vừa nhận được yêu cầu khôi phục mật khẩu cho tài khoản <code>{safeUsername}</code> thuộc trung tâm <strong>{safeCenter}</strong>.
                </p>
                <p style="margin:0 0 20px;line-height:1.6;font-size:14px;">
                  Nhấn vào nút bên dưới để xác nhận và đăng nhập vào hệ thống nhằm đặt lại mật khẩu mới:
                </p>
                <div style="text-align:center;margin:24px 0;">
                  <a href="{safeUrl}" style="display:inline-block;padding:12px 24px;background:#cb1c01;color:#ffffff;text-decoration:none;border-radius:999px;font-weight:700;font-size:14px;">
                    Xác nhận &amp; Đăng nhập đổi mật khẩu
                  </a>
                </div>
                <p style="margin:0 0 8px;font-size:12px;color:#7a6d60;line-height:1.5;">
                  Liên kết này có hiệu lực trong <strong>15 phút</strong> và chỉ sử dụng được <strong>1 lần</strong>.
                </p>
                <p style="margin:0 0 12px;font-size:12px;color:#7a6d60;word-break:break-all;">
                  Nếu nút không hoạt động, hãy sao chép liên kết sau vào trình duyệt:<br/>{safeUrl}
                </p>
                <hr style="border:none;border-top:1px solid #eee7dc;margin:16px 0;" />
                <p style="margin:0;font-size:12px;color:#7a6d60;">
                  Nếu bạn không yêu cầu khôi phục mật khẩu, vui lòng bỏ qua email này.
                </p>
              </div>
            </body>
            </html>
            """;

        return (subject, html, plainText);
    }
}
