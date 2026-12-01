using System;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.API.Controllers;
using EduTwin.BLL.AdaptivePractice;
using EduTwin.BLL.IdentityAndTenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.AdaptivePractice;

public class AdaptivePracticeControllerTests
{
    [Fact]
    public async Task GetHint_WhenSessionOrItemNotOwnedOrMissing_Returns404NotFound()
    {
        var engine = new Mock<IAdaptivePracticeEngine>();
        engine.Setup(e => e.GetHintAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<ulong>(),
                It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Session item not found."));

        var tenant = new Mock<ITenantContext>();
        tenant.SetupGet(t => t.IsResolved).Returns(true);
        tenant.SetupGet(t => t.CenterId).Returns(Guid.NewGuid());
        tenant.SetupGet(t => t.UserId).Returns(Guid.NewGuid());

        var controller = new AdaptivePracticeController(engine.Object, tenant.Object, TimeProvider.System)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.GetHint(Guid.NewGuid(), 12345UL, 1, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(notFound.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        Assert.Equal("SESSION_ITEM_NOT_FOUND", problem.Extensions["errorCode"]);
    }
}
