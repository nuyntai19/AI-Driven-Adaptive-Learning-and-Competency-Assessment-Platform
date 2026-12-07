using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.API.Middleware;
using EduTwin.API.Security;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Seeding;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.IdentityAndTenancy;

public sealed class PasswordRecoveryTests
{
    private static readonly DateTime FixedNow = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task FullRecoveryFlow_RequestConfirmSingleUseAndCompletePasswordReset_WorksEndToEnd()
    {
        using var fixture = await RecoveryFixture.CreateAsync(emailEnabled: true);

        // 1. Request recovery email
        var reqResult = await fixture.Service.RequestRecoveryAsync(
            new ForgotPasswordRequest { CenterCode = "EDUTWIN_A", Email = "Student01@Example.com" },
            "trace-req",
            CancellationToken.None);

        Assert.True(reqResult.IsSuccess);
        Assert.Equal(200, reqResult.StatusCode);
        Assert.Single(fixture.EmailSender.Sent);
        var sent = fixture.EmailSender.Sent[0];
        Assert.Equal("student01@example.com", sent.To);
        Assert.Contains("/xac-nhan-khoi-phuc?token=", sent.HtmlBody);

        var token = ExtractTokenFromBody(sent.PlainTextBody);
        Assert.False(string.IsNullOrWhiteSpace(token));

        // 2. Confirm link -> signs user in with MustChangePassword + PasswordRecovery, bumps AuthVersion, revokes old tokens
        var confirmResult = await fixture.Service.ConfirmRecoveryAsync(
            new ConfirmPasswordRecoveryRequest { Token = token },
            "127.0.0.1",
            "trace-confirm",
            CancellationToken.None);

        Assert.True(confirmResult.IsSuccess);
        Assert.NotNull(confirmResult.Data);
        Assert.True(confirmResult.Data!.User.MustChangePassword);
        Assert.True(confirmResult.Data.User.PasswordRecovery);
        Assert.Equal(2u, confirmResult.Data.User.AuthorizationVersion);
        Assert.True(fixture.JwtGenerator.IssuedRecoveryToken);

        var oldToken = await fixture.DbContext.RefreshTokens.SingleAsync(t => t.TokenHash == "old-active-hash");
        Assert.NotNull(oldToken.RevokedAt);

        // 3. Single-use enforcement: replaying the same token MUST fail
        var replayResult = await fixture.Service.ConfirmRecoveryAsync(
            new ConfirmPasswordRecoveryRequest { Token = token },
            "127.0.0.1",
            "trace-replay",
            CancellationToken.None);

        Assert.False(replayResult.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, replayResult.ErrorCode);

        // 4. Complete password reset without old password (requires recovery session flag)
        fixture.SetAuthenticatedCaller(fixture.CenterId, fixture.UserId, nameof(UserRole.Student), authVersion: 2);

        var deniedNonRecovery = await fixture.Service.CompleteRecoveryPasswordAsync(
            new CompletePasswordRecoveryRequest { NewPassword = "NewSecurePassword123!", ConfirmPassword = "NewSecurePassword123!" },
            isRecoverySession: false,
            "trace-denied",
            CancellationToken.None);
        Assert.False(deniedNonRecovery.IsSuccess);
        Assert.Equal(403, deniedNonRecovery.StatusCode);

        var completeResult = await fixture.Service.CompleteRecoveryPasswordAsync(
            new CompletePasswordRecoveryRequest { NewPassword = "NewSecurePassword123!", ConfirmPassword = "NewSecurePassword123!" },
            isRecoverySession: true,
            "trace-complete",
            CancellationToken.None);

        Assert.True(completeResult.IsSuccess);
        var updatedUser = await fixture.DbContext.Users.SingleAsync(u => u.UserId == fixture.UserId);
        Assert.False(updatedUser.MustChangePassword);
        Assert.Equal(3u, updatedUser.AuthVersion);
        Assert.Equal(
            PasswordVerificationResult.Success,
            fixture.PasswordHasher.VerifyHashedPassword(updatedUser, updatedUser.PasswordHash, "NewSecurePassword123!"));
        Assert.All(
            await fixture.DbContext.RefreshTokens.Where(t => t.UserId == fixture.UserId).ToListAsync(),
            t => Assert.NotNull(t.RevokedAt));
    }

    [Theory]
    [InlineData("PLATFORM", "student01@example.com")]
    [InlineData("UNKNOWN_CENTER", "student01@example.com")]
    [InlineData("EDUTWIN_A", "nobody@example.com")]
    public async Task RequestRecovery_AntiEnumeration_ReturnsGenericSuccessWithoutSendingEmail(string centerCode, string email)
    {
        using var fixture = await RecoveryFixture.CreateAsync(emailEnabled: true);

        var result = await fixture.Service.RequestRecoveryAsync(
            new ForgotPasswordRequest { CenterCode = centerCode, Email = email },
            "trace-enum",
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.StatusCode);
        Assert.Empty(fixture.EmailSender.Sent);
    }

    [Theory]
    [InlineData("", "student01@example.com")]
    [InlineData("EDUTWIN_A", "")]
    [InlineData("EDUTWIN_A", "not-an-email")]
    [InlineData("EDUTWIN_A", "a@b")]
    public async Task RequestRecovery_InvalidInput_Returns400(string centerCode, string email)
    {
        using var fixture = await RecoveryFixture.CreateAsync(emailEnabled: true);

        var result = await fixture.Service.RequestRecoveryAsync(
            new ForgotPasswordRequest { CenterCode = centerCode, Email = email },
            "trace-invalid",
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
        Assert.Empty(fixture.EmailSender.Sent);
    }

    [Fact]
    public async Task RequestRecovery_WhenSmtpDisabled_Returns503ForMatchedAccount()
    {
        using var fixture = await RecoveryFixture.CreateAsync(emailEnabled: false);

        var result = await fixture.Service.RequestRecoveryAsync(
            new ForgotPasswordRequest { CenterCode = "EDUTWIN_A", Email = "student01@example.com" },
            "trace-disabled",
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(503, result.StatusCode);
    }

    [Fact]
    public async Task AuthorizationVersionMiddleware_AllowsCompletePasswordRecovery_WhenMustChangePassword()
    {
        using var fixture = await RecoveryFixture.CreateAsync(emailEnabled: true);
        var user = await fixture.DbContext.Users.SingleAsync(u => u.UserId == fixture.UserId);
        user.MustChangePassword = true;
        await fixture.DbContext.SaveChangesAsync();

        fixture.SetAuthenticatedCaller(fixture.CenterId, fixture.UserId, nameof(UserRole.Student), authVersion: user.AuthVersion);

        var allowed = false;
        var middleware = new AuthorizationVersionMiddleware(_ =>
        {
            allowed = true;
            return Task.CompletedTask;
        });

        var recoveryContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", fixture.UserId.ToString("D"))], "Bearer")),
            Request = { Path = "/api/v1/account/me/complete-password-recovery" }
        };
        await middleware.InvokeAsync(recoveryContext, fixture.TenantContext.Object, fixture.DbContext);
        Assert.True(allowed);

        var blockedAllowed = false;
        var blockedMiddleware = new AuthorizationVersionMiddleware(_ =>
        {
            blockedAllowed = true;
            return Task.CompletedTask;
        });
        var blockedContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", fixture.UserId.ToString("D"))], "Bearer")),
            Request = { Path = "/api/v1/subjects" }
        };
        blockedContext.Response.Body = new MemoryStream();
        await blockedMiddleware.InvokeAsync(blockedContext, fixture.TenantContext.Object, fixture.DbContext);
        Assert.False(blockedAllowed);
        Assert.Equal(403, blockedContext.Response.StatusCode);
    }

    private static string ExtractTokenFromBody(string plainTextBody)
    {
        var marker = "/xac-nhan-khoi-phuc?token=";
        var start = plainTextBody.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0);
        var rest = plainTextBody[(start + marker.Length)..];
        var end = rest.IndexOfAny(['\r', '\n', ' ']);
        var encoded = end >= 0 ? rest[..end] : rest;
        return Uri.UnescapeDataString(encoded);
    }

    private sealed class FakeEmailSender(bool isEnabled) : IEmailSender
    {
        public bool IsEnabled => isEnabled;
        public string PublicWebBaseUrl => "http://localhost:3000";
        public List<(string To, string Subject, string HtmlBody, string PlainTextBody)> Sent { get; } = [];

        public Task SendAsync(string toEmail, string subject, string htmlBody, string plainTextBody, CancellationToken cancellationToken = default)
        {
            Sent.Add((toEmail, subject, htmlBody, plainTextBody));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeJwtGenerator : IJwtTokenGenerator
    {
        public bool IssuedRecoveryToken { get; private set; }
        public string GenerateToken(User user, Guid centerId) => $"jwt-{user.UserId}-{user.AuthVersion}";
        public string GeneratePasswordRecoveryToken(User user, Guid centerId)
        {
            IssuedRecoveryToken = true;
            return $"jwt-recovery-{user.UserId}-{user.AuthVersion}";
        }
    }

    private sealed class RecoveryFixture : IDisposable
    {
        public Guid CenterId { get; } = Guid.NewGuid();
        public Guid UserId { get; } = Guid.NewGuid();
        public EduTwinDbContext DbContext { get; }
        public Mock<ITenantContext> TenantContext { get; } = new();
        public PasswordHasher<User> PasswordHasher { get; } = new();
        public FakeJwtGenerator JwtGenerator { get; } = new();
        public FakeEmailSender EmailSender { get; }
        public PasswordRecoveryService Service { get; }

        private RecoveryFixture(EduTwinDbContext dbContext, FakeEmailSender emailSender)
        {
            DbContext = dbContext;
            EmailSender = emailSender;

            var scopeFactory = new Mock<IBackgroundTenantScopeFactory>();
            scopeFactory.Setup(s => s.BeginScope(It.IsAny<Guid>())).Returns(Mock.Of<IDisposable>());

            var authReader = new Mock<IAuthorizationSnapshotReader>();
            authReader.Setup(r => r.ReadForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AuthorizationSnapshot([], []));

            var timeProvider = new Mock<TimeProvider>();
            timeProvider.Setup(t => t.GetUtcNow()).Returns(new DateTimeOffset(FixedNow));

            var dataProtection = DataProtectionProvider.Create("EduTwin.PasswordRecoveryTests");
            var protector = new DataProtectionPasswordRecoveryTokenProtector(dataProtection);

            Service = new PasswordRecoveryService(
                dbContext,
                TenantContext.Object,
                scopeFactory.Object,
                PasswordHasher,
                JwtGenerator,
                new RefreshTokenCodec(),
                authReader.Object,
                protector,
                emailSender,
                timeProvider.Object);
        }

        public void SetAuthenticatedCaller(Guid centerId, Guid userId, string role, uint authVersion)
        {
            TenantContext.SetupGet(t => t.IsResolved).Returns(true);
            TenantContext.SetupGet(t => t.CenterId).Returns(centerId);
            TenantContext.SetupGet(t => t.UserId).Returns(userId);
            TenantContext.SetupGet(t => t.Role).Returns(role);
            TenantContext.SetupGet(t => t.AuthVersion).Returns(authVersion);
        }

        public static async Task<RecoveryFixture> CreateAsync(bool emailEnabled)
        {
            var centerId = Guid.NewGuid();
            var accessor = new Mock<ITenantIdAccessor>();
            var options = new DbContextOptionsBuilder<EduTwinDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            var db = new EduTwinDbContext(options, accessor.Object);
            var fixture = new RecoveryFixture(db, new FakeEmailSender(emailEnabled));
            accessor.SetupGet(a => a.CenterId).Returns(fixture.CenterId);

            db.Centers.Add(new Center
            {
                CenterId = fixture.CenterId,
                CenterCode = "EDUTWIN_A",
                CenterName = "EduTwin Center A",
                Status = CenterStatus.Active,
                Timezone = "Asia/Ho_Chi_Minh",
                CreatedAt = FixedNow,
                UpdatedAt = FixedNow,
                RowVersion = 1
            });

            var user = new User
            {
                UserId = fixture.UserId,
                CenterId = fixture.CenterId,
                Username = "student01",
                DisplayName = "Học Sinh 01",
                Email = "student01@example.com",
                Phone = "+84912345678",
                RoleName = UserRole.Student,
                Status = UserStatus.Active,
                AuthVersion = 1,
                MustChangePassword = false,
                CreatedAt = FixedNow,
                UpdatedAt = FixedNow,
                RowVersion = 1
            };
            user.PasswordHash = fixture.PasswordHasher.HashPassword(user, "InitialPassword123!");
            db.Users.Add(user);

            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = fixture.UserId,
                CenterId = fixture.CenterId,
                TokenHash = "old-active-hash",
                ExpiresAt = FixedNow.AddDays(7),
                CreatedAt = FixedNow,
                CreatedBy = fixture.UserId
            });

            await db.SaveChangesAsync();
            return fixture;
        }

        public void Dispose() => DbContext.Dispose();
    }
}
