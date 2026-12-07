using EduTwin.API.Controllers;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Organization;

public class CenterContactPolicyTests
{
    [Theory]
    [InlineData("Person@Example.com", "0912 345 678", "person@example.com", "+84912345678")]
    [InlineData("gv.toan+1@school.edu.vn", "+84 381 234 567", "gv.toan+1@school.edu.vn", "+84381234567")]
    [InlineData("a@b.vn", "056-123-4567", "a@b.vn", "+84561234567")]
    [InlineData("student_01@edutwin.vn", "070.123.4567", "student_01@edutwin.vn", "+84701234567")]
    [InlineData("teacher-1@edutwin.vn", "0891234567", "teacher-1@edutwin.vn", "+84891234567")]
    [InlineData("intl@example.org", "+1 415 555 2671", "intl@example.org", "+14155552671")]
    public void Normalize_RequireAll_AcceptsValidContact(
        string rawEmail,
        string rawPhone,
        string expectedEmail,
        string expectedPhone)
    {
        var (email, phone, error) = CenterContactPolicy.Normalize(
            rawEmail,
            rawPhone,
            new DateOnly(2008, 4, 15),
            requireAll: true);

        Assert.Null(error);
        Assert.Equal(expectedEmail, email);
        Assert.Equal(expectedPhone, phone);
    }

    [Theory]
    [InlineData(null, "0912345678", true, "Email là bắt buộc.")]
    [InlineData("   ", "0912345678", true, "Email là bắt buộc.")]
    [InlineData("ok@example.com", null, true, "SĐT cá nhân là bắt buộc.")]
    [InlineData("ok@example.com", "   ", true, "SĐT cá nhân là bắt buộc.")]
    [InlineData("ok@example.com", "0912345678", false, "Ngày sinh là bắt buộc.")]
    public void Normalize_RequireAll_RejectsMissingFields(
        string? rawEmail,
        string? rawPhone,
        bool hasDob,
        string expectedError)
    {
        DateOnly? dob = hasDob ? new DateOnly(2008, 4, 15) : null;
        var (email, phone, error) = CenterContactPolicy.Normalize(rawEmail, rawPhone, dob, requireAll: true);

        Assert.Null(email);
        Assert.Null(phone);
        Assert.Equal(expectedError, error);
    }

    [Theory]
    [InlineData("a@b")]
    [InlineData("a@b.c")]
    [InlineData(".abc@example.com")]
    [InlineData("abc.@example.com")]
    [InlineData("a..b@example.com")]
    [InlineData("abc@-example.com")]
    [InlineData("abc@example-.com")]
    [InlineData("a b@example.com")]
    [InlineData("not-an-email")]
    public void Normalize_RejectsInvalidEmailRegex(string invalidEmail)
    {
        var (_, _, error) = CenterContactPolicy.Normalize(
            invalidEmail,
            "0912345678",
            new DateOnly(2008, 4, 15),
            requireAll: true);

        Assert.Equal("Email không hợp lệ.", error);
    }

    [Theory]
    [InlineData("0123456789")]
    [InlineData("0241234567")]
    [InlineData("091234567")]
    [InlineData("09123456789")]
    [InlineData("1234567890")]
    [InlineData("---0912345678")]
    [InlineData("0912abc678")]
    [InlineData("+8412345678")]
    [InlineData("+8491234567")]
    public void Normalize_RejectsInvalidPhoneRegex(string invalidPhone)
    {
        var (_, _, error) = CenterContactPolicy.Normalize(
            "valid@example.com",
            invalidPhone,
            new DateOnly(2008, 4, 15),
            requireAll: true);

        Assert.NotNull(error);
        Assert.Contains("SĐT cá nhân không hợp lệ", error);
    }

    [Fact]
    public void Normalize_RejectsFutureOrTooOldBirthDate()
    {
        var future = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        var (_, _, futureError) = CenterContactPolicy.Normalize("valid@example.com", "0912345678", future, requireAll: true);
        Assert.Equal("Ngày sinh không thể ở tương lai.", futureError);

        var (_, _, tooOldError) = CenterContactPolicy.Normalize("valid@example.com", "0912345678", new DateOnly(1899, 12, 31), requireAll: true);
        Assert.Equal("Ngày sinh không hợp lệ.", tooOldError);
    }

    [Fact]
    public void Normalize_OptionalMode_AllowsBlankContactForLegacyUpdate()
    {
        var (email, phone, error) = CenterContactPolicy.Normalize(null, null, null, requireAll: false);
        Assert.Null(error);
        Assert.Null(email);
        Assert.Null(phone);
    }

    [Theory]
    [InlineData(true, null, "0912345678", true)]
    [InlineData(true, "gv@example.com", null, true)]
    [InlineData(true, "gv@example.com", "0912345678", false)]
    [InlineData(true, "invalid@email", "0912345678", true)]
    [InlineData(true, "gv@example.com", "0123456789", true)]
    [InlineData(false, null, "0912345678", true)]
    [InlineData(false, "hs@example.com", null, true)]
    [InlineData(false, "hs@example.com", "0912345678", false)]
    [InlineData(false, "invalid@email", "0912345678", true)]
    [InlineData(false, "hs@example.com", "091234567", true)]
    public async Task CenterAccountsController_RejectsMissingOrInvalidContact_OnCreate(
        bool isTeacher,
        string? email,
        string? phone,
        bool hasDob)
    {
        var centerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var fixedNow = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.IsResolved).Returns(true);
        tenant.Setup(t => t.CenterId).Returns(centerId);
        tenant.Setup(t => t.UserId).Returns(managerId);
        tenant.Setup(t => t.Role).Returns(nameof(UserRole.CenterManager));
        var filterTenant = new Mock<ITenantIdAccessor>();
        filterTenant.Setup(t => t.CenterId).Returns(centerId);

        var options = new DbContextOptionsBuilder<EduTwinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        using var db = new EduTwinDbContext(options, filterTenant.Object);
        db.Centers.Add(new Center
        {
            CenterId = centerId,
            CenterCode = "TEST",
            CenterName = "Test Center",
            Status = CenterStatus.Active,
            Timezone = "Asia/Ho_Chi_Minh",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            RowVersion = 1
        });
        var subject = new Subject
        {
            SubjectId = Guid.NewGuid(),
            CenterId = centerId,
            SubjectCode = "MATH",
            SubjectName = "Toán",
            IsActive = true,
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            RowVersion = 1
        };
        db.Subjects.Add(subject);
        AccountRoleTestSeed.Add(db, centerId, UserRole.Teacher, fixedNow);
        AccountRoleTestSeed.Add(db, centerId, UserRole.Student, fixedNow);
        await db.SaveChangesAsync();

        var time = new Mock<TimeProvider>();
        time.Setup(t => t.GetUtcNow()).Returns(new DateTimeOffset(fixedNow));
        var hasher = new PasswordHasher<User>();
        var createTeacher = new CreateTeacherUseCase(db, tenant.Object, time.Object, hasher);
        var createStudent = new CreateStudentUseCase(db, tenant.Object, hasher, time.Object, Mock.Of<ILogger<CreateStudentUseCase>>());
        var controller = new CenterAccountsController(db, tenant.Object, createTeacher, createStudent, Mock.Of<IAuthorizationService>(MockBehavior.Strict));

        var row = new RosterInput(
            "new.account",
            "Nguyễn Văn A",
            isTeacher ? null : 10,
            isTeacher ? "MATH" : null,
            null,
            new ContactInput(email, phone, hasDob ? new DateOnly(2008, 1, 1) : null));
        var batch = new RosterBatch([row], false);

        var result = isTeacher
            ? await controller.Teachers(batch, default)
            : await controller.Students(batch, default);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.Users.ToListAsync());
    }
}
