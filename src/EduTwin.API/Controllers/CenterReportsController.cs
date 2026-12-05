using EduTwin.BLL.Organization;
using EduTwin.Contracts.Organization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduTwin.API.Controllers;

[ApiController]
[Route("api/v1/center-reports")]
[Authorize(Policy = "dashboards.center.read")]
[Authorize(Policy = "organization.classes.read")]
[Authorize(Policy = "organization.students.read")]
public sealed class CenterReportsController(CenterAcademicReportService reports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] CenterAcademicReportQuery query, CancellationToken ct)
    {
        try {
            var report = await reports.ExecuteAsync(query, ct);
            return report == null ? Forbid() : Ok(new { Data = report });
        } catch (ArgumentException) {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Bộ lọc không hợp lệ.", Detail = "Chọn Khối 10–12 và ngày bắt đầu không sau ngày kết thúc." });
        }
    }
}
