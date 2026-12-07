using System;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Seeding;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.Contracts.Platform;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.IdentityAndTenancy;

public sealed class AccountSecurityContactTests
{
    private static readonly DateTime FixedNow = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task UpdateOwnContact_CenterManager_SavesNormalizedEmailAndPhone_AndExposesInSecurityProfile()
    {
        var centerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        using var db = CreateDb(centerId);
        await SeedCenterAndUserAsync(db, centerId, "CENTER_A", managerId, "mgr1", UserRole.CenterManager);

        var tenant = CreateTenant(centerId, managerId, nameof(UserRole.CenterManager));
        var sut = CreateService(db, tenant.Object);

        var result = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest
            {
                Email = "  Manager.One@Example.COM ",
                Phone = "0912 345 678"
            },
            "trace-contact-1",
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal("manager.one@example.com", result.Data!.Email);
        Assert.Equal("+84912345678", result.Data.Phone);

        var profile = await sut.GetSecurityProfileAsync("trace-profile-1", CancellationToken.None);
        Assert.True(profile.IsSuccess);
        Assert.Equal("manager.one@example.com", profile.Data!.Email);
        Assert.Equal("+84912345678", profile.Data.Phone);

        var audit = await db.AuthorizationAuditLogs
            .FirstOrDefaultAsync(a => a.ActionType == "CenterManagerContactUpdated" && a.ActorUserId == managerId);
        Assert.NotNull(audit);
        Assert.DoesNotContain("manager.one@example.com", audit!.AfterData ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("912345678", audit.AfterData ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UpdateOwnContact_DuplicateEmailOrPhoneInSameCenter_ReturnsDuplicateResource()
    {
        var centerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        using var db = CreateDb(centerId);
        await SeedCenterAndUserAsync(db, centerId, "CENTER_A", managerId, "mgr1", UserRole.CenterManager);
        await SeedUserOnlyAsync(db, centerId, studentId, "student1", UserRole.Student, "taken@example.com", "+84911112222");

        var tenant = CreateTenant(centerId, managerId, nameof(UserRole.CenterManager));
        var sut = CreateService(db, tenant.Object);

        var dupEmail = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest { Email = "TAKEN@example.com" },
            "trace-dup-email",
            CancellationToken.None);
        Assert.False(dupEmail.IsSuccess);
        Assert.Equal(ErrorCodes.DuplicateResource, dupEmail.ErrorCode);

        var dupPhone = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest { Email = "unique.mgr@example.com", Phone = "0911112222" },
            "trace-dup-phone",
            CancellationToken.None);
        Assert.False(dupPhone.IsSuccess);
        Assert.Equal(ErrorCodes.DuplicateResource, dupPhone.ErrorCode);
    }

    [Fact]
    public async Task UpdateOwnContact_SameEmailInDifferentCenter_Succeeds()
    {
        var centerA = Guid.NewGuid();
        var centerB = Guid.NewGuid();
        var managerA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        using var db = CreateDb(centerA);
        await SeedCenterAndUserAsync(db, centerA, "CENTER_A", managerA, "mgr_a", UserRole.CenterManager);
        await SeedCenterAndUserAsync(db, centerB, "CENTER_B", userB, "mgr_b", UserRole.CenterManager, "shared@example.com", "+84912345678");

        var tenant = CreateTenant(centerA, managerA, nameof(UserRole.CenterManager));
        var sut = CreateService(db, tenant.Object);

        var result = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest { Email = "shared@example.com", Phone = "0912345678" },
            "trace-cross-center",
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("shared@example.com", result.Data!.Email);
        Assert.Equal("+84912345678", result.Data.Phone);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("invalid-email", null)]
    [InlineData("valid@example.com", "0241234567")]
    public async Task UpdateOwnContact_InvalidEmailOrPhone_ReturnsValidationFailed(string email, string? phone)
    {
        var centerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        using var db = CreateDb(centerId);
        await SeedCenterAndUserAsync(db, centerId, "CENTER_A", managerId, "mgr1", UserRole.CenterManager);

        var tenant = CreateTenant(centerId, managerId, nameof(UserRole.CenterManager));
        var sut = CreateService(db, tenant.Object);

        var result = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest { Email = email, Phone = phone },
            "trace-invalid",
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.ErrorCode);
    }

    [Theory]
    [InlineData(nameof(UserRole.Student), false)]
    [InlineData(nameof(UserRole.Teacher), false)]
    [InlineData(nameof(UserRole.PlatformAdmin), true)]
    public async Task UpdateOwnContact_NonCenterManager_ReturnsForbiddenResource(string role, bool isPlatform)
    {
        var centerId = isPlatform ? AuthorizationBootstrapper.ReservedPlatformCenterId : Guid.NewGuid();
        var userId = Guid.NewGuid();
        using var db = CreateDb(centerId);
        await SeedCenterAndUserAsync(db, centerId, isPlatform ? "PLATFORM" : "CENTER_A", userId, "user1", Enum.Parse<UserRole>(role));

        var tenant = CreateTenant(centerId, userId, role);
        var sut = CreateService(db, tenant.Object);

        var result = await sut.UpdateOwnContactAsync(
            new UpdateAccountContactRequest { Email = "user1@example.com" },
            "trace-forbidden",
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ForbiddenResource, result.ErrorCode);
    }

    private static EduTwinDbContext CreateDb(Guid activeCenterId)
    {
        var options = new DbContextOptionsBuilder<EduTwinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        var accessor = new Mock<ITenantIdAccessor>();
        accessor.Setup(a => a.CenterId).Returns(activeCenterId);
        return new EduTwinDbContext(options, accessor.Object);
    }

    private static Mock<ITenantContext> CreateTenant(Guid centerId, Guid userId, string role)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.IsResolved).Returns(true);
        tenant.Setup(t => t.CenterId).Returns(centerId);
        tenant.Setup(t => t.UserId).Returns(userId);
        tenant.Setup(t => t.Role).Returns(role);
        return tenant;
    }

    private static AccountSecurityService CreateService(EduTwinDbContext db, ITenantContext tenant)
    {
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(FixedNow, TimeSpan.Zero));
        return new AccountSecurityService(db, tenant, new PasswordHasher<User>(), clock.Object);
    }

    private static async Task SeedCenterAndUserAsync(
        EduTwinDbContext db,
        Guid centerId,
        string centerCode,
        Guid userId,
        string username,
        UserRole role,
        string? email = null,
        string? phone = null)
    {
        db.Centers.Add(new Center
        {
            CenterId = centerId,
            CenterCode = centerCode,
            CenterName = $"Center {centerCode}",
            Timezone = "Asia/Ho_Chi_Minh",
            Status = CenterStatus.Active,
            CreatedAt = FixedNow,
            UpdatedAt = FixedNow,
            RowVersion = 1
        });
        await SeedUserOnlyAsync(db, centerId, userId, username, role, email, phone);
    }

    private static async Task SeedUserOnlyAsync(
        EduTwinDbContext db,
        Guid centerId,
        Guid userId,
        string username,
        UserRole role,
        string? email = null,
        string? phone = null)
    {
        db.Users.Add(new User
        {
            UserId = userId,
            CenterId = centerId,
            Username = username,
            DisplayName = $"User {username}",
            Email = email,
            Phone = phone,
            PasswordHash = "hash",
            RoleName = role,
            Status = UserStatus.Active,
            AuthVersion = 1,
            RowVersion = 1,
            CreatedAt = FixedNow,
            UpdatedAt = FixedNow
        });
        await db.SaveChangesAsync();
    }
}
