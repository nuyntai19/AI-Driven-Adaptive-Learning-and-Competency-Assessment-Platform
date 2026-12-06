using System.Security.Claims;
using EduTwin.API.Controllers;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Organization;

public class EnrollmentPermissionTests
{
    private static IAuthorizationService Denied()
    {
        var mock = new Mock<IAuthorizationService>(MockBehavior.Strict);
        mock.Setup(x => x.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null, "organization.classes.manage_members"))
            .ReturnsAsync(AuthorizationResult.Failed());
        return mock.Object;
    }

    private static ControllerContext Context()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore();
        return new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() } };
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task BatchWithEnrollment_RejectsWholeRequestBeforeDatabase(bool preview, bool byName)
    {
        var tenant = Mock.Of<ITenantContext>(t => t.IsResolved && t.Role == "CenterManager" &&
            t.CenterId == Guid.NewGuid() && t.UserId == Guid.NewGuid());
        var api = new CenterAccountsController(null!, tenant, null!, null!, Denied()) { ControllerContext = Context() };
        var plain = new RosterInput("a","A",10,null,null,new ContactInput(null,null,null));
        var enrollment = byName ? plain with { Classes = "Lớp Toán 10" } : plain with { ClassIds = [Guid.NewGuid()] };
        var result = await api.Students(new RosterBatch([plain,enrollment],preview), default);
        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task LegacyCreateWithClass_RequiresMembershipPermission()
    {
        var api = new StudentsController(null!,null!,null!,null!,null!,null!,TimeProvider.System) { ControllerContext = Context() };
        var result = await api.CreateStudent(new CreateStudentRequest { ClassIds = [Guid.NewGuid()] }, Denied(), default);
        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }
}
