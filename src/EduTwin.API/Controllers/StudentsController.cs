using System;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.BLL.DigitalTwin;
using EduTwin.BLL.Dashboards;
using EduTwin.API.Security;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.Contracts.Dashboards;
using EduTwin.Contracts.DigitalTwin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace EduTwin.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class StudentsController : ControllerBase
{
    private readonly IListStudentsUseCase _listStudentsUseCase;
    private readonly IGetStudentUseCase _getStudentUseCase;
    private readonly ICreateStudentUseCase _createStudentUseCase;
    private readonly IUpdateStudentUseCase _updateStudentUseCase;
    private readonly IUpsertStudentSubjectGoalUseCase _upsertStudentSubjectGoalUseCase;
    private readonly IListStudentSubjectGoalsUseCase _listStudentSubjectGoalsUseCase;
    private readonly IGetStudentDashboardUseCase _getStudentDashboardUseCase;
    private readonly IGetStudentTwinUseCase _getStudentTwinUseCase;
    private readonly IGetStudentTwinHistoryUseCase _getStudentTwinHistoryUseCase;
    private readonly IDeleteStudentUseCase _deleteStudentUseCase;
    private readonly IResetAccountPasswordUseCase _resetAccountPasswordUseCase;
    private readonly TimeProvider _timeProvider;

    public StudentsController(
        IListStudentsUseCase listStudentsUseCase,
        IGetStudentUseCase getStudentUseCase,
        ICreateStudentUseCase createStudentUseCase,
        IUpdateStudentUseCase updateStudentUseCase,
        IUpsertStudentSubjectGoalUseCase upsertStudentSubjectGoalUseCase,
        IListStudentSubjectGoalsUseCase listStudentSubjectGoalsUseCase,
        TimeProvider timeProvider)
        : this(
            listStudentsUseCase,
            getStudentUseCase,
            createStudentUseCase,
            updateStudentUseCase,
            upsertStudentSubjectGoalUseCase,
            listStudentSubjectGoalsUseCase,
            null!,
            null!,
            null!,
            null!,
            null!,
            timeProvider)
    {
    }

    public StudentsController(
        IListStudentsUseCase listStudentsUseCase,
        IGetStudentUseCase getStudentUseCase,
        ICreateStudentUseCase createStudentUseCase,
        IUpdateStudentUseCase updateStudentUseCase,
        IUpsertStudentSubjectGoalUseCase upsertStudentSubjectGoalUseCase,
        IListStudentSubjectGoalsUseCase listStudentSubjectGoalsUseCase,
        IGetStudentDashboardUseCase getStudentDashboardUseCase,
        IGetStudentTwinUseCase getStudentTwinUseCase,
        IGetStudentTwinHistoryUseCase getStudentTwinHistoryUseCase,
        TimeProvider timeProvider)
        : this(
            listStudentsUseCase,
            getStudentUseCase,
            createStudentUseCase,
            updateStudentUseCase,
            upsertStudentSubjectGoalUseCase,
            listStudentSubjectGoalsUseCase,
            getStudentDashboardUseCase,
            getStudentTwinUseCase,
            getStudentTwinHistoryUseCase,
            null!,
            null!,
            timeProvider)
    {
    }

    [ActivatorUtilitiesConstructor]
    public StudentsController(
        IListStudentsUseCase listStudentsUseCase,
        IGetStudentUseCase getStudentUseCase,
        ICreateStudentUseCase createStudentUseCase,
        IUpdateStudentUseCase updateStudentUseCase,
        IUpsertStudentSubjectGoalUseCase upsertStudentSubjectGoalUseCase,
        IListStudentSubjectGoalsUseCase listStudentSubjectGoalsUseCase,
        IGetStudentDashboardUseCase getStudentDashboardUseCase,
        IGetStudentTwinUseCase getStudentTwinUseCase,
        IGetStudentTwinHistoryUseCase getStudentTwinHistoryUseCase,
        IDeleteStudentUseCase deleteStudentUseCase,
        IResetAccountPasswordUseCase resetAccountPasswordUseCase,
        TimeProvider timeProvider)
    {
        _listStudentsUseCase = listStudentsUseCase;
        _getStudentUseCase = getStudentUseCase;
        _createStudentUseCase = createStudentUseCase;
        _updateStudentUseCase = updateStudentUseCase;
        _upsertStudentSubjectGoalUseCase = upsertStudentSubjectGoalUseCase;
        _listStudentSubjectGoalsUseCase = listStudentSubjectGoalsUseCase;
        _getStudentDashboardUseCase = getStudentDashboardUseCase;
        _getStudentTwinUseCase = getStudentTwinUseCase;
        _getStudentTwinHistoryUseCase = getStudentTwinHistoryUseCase;
        _deleteStudentUseCase = deleteStudentUseCase;
        _resetAccountPasswordUseCase = resetAccountPasswordUseCase;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    [Authorize(Policy = "organization.students.read")]
    public async Task<IActionResult> ListStudents([FromQuery] StudentListQuery query, CancellationToken cancellationToken)
    {
        var result = await _listStudentsUseCase.ExecuteAsync(query, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new StudentListResponse
            {
                Data = (System.Collections.Generic.IReadOnlyList<StudentDto>)result.Data!,
                Meta = new PagedMetaDto
                {
                    Page = query.Page,
                    PageSize = query.PageSize,
                    TotalItems = result.TotalItems,
                    TotalPages = result.TotalPages,
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Không tìm thấy học viên hoặc dữ liệu không khả dụng.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{studentId}")]
    [Authorize(Policy = "organization.students.read")]
    public async Task<IActionResult> GetStudent(Guid studentId, CancellationToken cancellationToken)
    {
        var result = await _getStudentUseCase.ExecuteAsync(studentId, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new StudentDetailResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Không tìm thấy học viên hoặc dữ liệu không khả dụng.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost]
    [Authorize(Policy = "organization.students.create")]
    public async Task<IActionResult> CreateStudent([FromBody] CreateStudentRequest request, [FromServices] IAuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (request.ClassIds is { Count: > 0 } && !(await authorization.AuthorizeAsync(User, null, "organization.classes.manage_members")).Succeeded)
            return Problem(statusCode:403, detail:"Bạn chưa có quyền quản lý thành viên lớp. Hãy bỏ chọn lớp để tạo học sinh chưa xếp lớp.");
        var result = await _createStudentUseCase.ExecuteAsync(request, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new StudentResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return CreatedAtAction(nameof(GetStudent), new { studentId = result.Data!.StudentId }, response);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = result.ErrorMessage ?? "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Lớp học không tồn tại hoặc không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.DuplicateResource)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Dữ liệu đã tồn tại.",
                Detail = "Tên đăng nhập này đã tồn tại trong trung tâm.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPatch("{studentId}")]
    [Authorize(Policy = "organization.students.update")]
    public async Task<IActionResult> UpdateStudent(Guid studentId, [FromBody] UpdateStudentRequest request, CancellationToken cancellationToken)
    {
        if (request == null)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = ErrorCodes.ValidationFailed }
            });
        }

        var result = await _updateStudentUseCase.ExecuteAsync(studentId, request, cancellationToken);
        if (result.ErrorCode == ErrorCodes.ContactInvalid)
            return UnprocessableEntity(new ProblemDetails { Status = 422, Title = "Thông tin liên hệ không hợp lệ",
                Detail = result.ErrorMessage, Extensions = { ["errorCode"] = ErrorCodes.ContactInvalid } });

        if (result.IsSuccess)
        {
            var response = new StudentResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = result.ErrorMessage ?? "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Không tìm thấy học viên hoặc dữ liệu không khả dụng.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Dữ liệu đã bị thay đổi.",
                Detail = "Thông tin học viên đã được cập nhật bởi một người khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.StudentGradeChangeBlocked)
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Chưa thể đổi khối học sinh.",
                Detail = result.ErrorMessage,
                Instance = HttpContext.Request.Path,
                Extensions = { ["errorCode"] = result.ErrorCode, ["traceId"] = HttpContext.TraceIdentifier }
            });

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpDelete("{studentId:guid}")]
    [Authorize(Policy = "organization.students.delete")]
    public async Task<IActionResult> DeleteStudent([FromRoute] Guid studentId, CancellationToken cancellationToken)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await _deleteStudentUseCase.ExecuteAsync(studentId, traceId, cancellationToken);

        if (result.IsSuccess)
        {
            return NoContent();
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Title = "Không tìm thấy dữ liệu.",
                Status = StatusCodes.Status404NotFound,
                Detail = "Học viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ResourceNotFound }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Title = "Dữ liệu bị lỗi đồng bộ.",
                Status = StatusCodes.Status409Conflict,
                Detail = "Dữ liệu học viên đã bị thay đổi bởi một phiên làm việc khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ConcurrencyConflict }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost("{studentId:guid}/reset-password")]
    [Authorize(Policy = "organization.students.reset_password")]
    public async Task<IActionResult> ResetStudentPassword(
        [FromRoute] Guid studentId,
        [FromBody] ResetAccountPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await _resetAccountPasswordUseCase.ExecuteAsync(
            studentId,
            nameof(UserRole.Student),
            request,
            traceId,
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(new ResetAccountPasswordResponse
            {
                Data = new ResetAccountPasswordData
                {
                    TargetUserId = result.TargetUserId!,
                    NewRowVersion = result.NewRowVersion!
                },
                Meta = new MetaDto
                {
                    TraceId = traceId,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Title = "Dữ liệu không hợp lệ.",
                Status = StatusCodes.Status400BadRequest,
                Detail = result.ErrorMessage ?? "Thông tin đặt lại mật khẩu không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ValidationFailed }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Title = "Không tìm thấy dữ liệu.",
                Status = StatusCodes.Status404NotFound,
                Detail = result.ErrorMessage ?? "Học viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ResourceNotFound }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Title = "Dữ liệu bị lỗi đồng bộ.",
                Status = StatusCodes.Status409Conflict,
                Detail = result.ErrorMessage ?? "Dữ liệu người dùng đã bị thay đổi bởi một phiên làm việc khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ConcurrencyConflict }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPut("{studentId}/goals/{subjectId}")]
    [Authorize(Policy = CompositePermissionPolicies.StudentTwinUpdate)]
    public async Task<IActionResult> UpsertStudentSubjectGoal(Guid studentId, Guid subjectId, [FromBody] UpsertStudentSubjectGoalRequest request, CancellationToken cancellationToken)
    {
        if (request == null)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = ErrorCodes.ValidationFailed }
            });
        }

        var result = await _upsertStudentSubjectGoalUseCase.ExecuteAsync(studentId, subjectId, request, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new StudentSubjectGoalResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu đầu vào không hợp lệ.",
                Detail = "Vui lòng kiểm tra lại thông tin cung cấp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Không tìm thấy học viên hoặc dữ liệu không khả dụng.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Dữ liệu đã bị thay đổi.",
                Detail = "Thông tin đã được cập nhật bởi một người khác. Vui lòng thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{studentId}/goals")]
    [Authorize(Policy = CompositePermissionPolicies.StudentTwinRead)]
    public async Task<IActionResult> ListStudentSubjectGoals(Guid studentId, CancellationToken cancellationToken)
    {
        var result = await _listStudentSubjectGoalsUseCase.ExecuteAsync(studentId, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new StudentSubjectGoalListResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = "Không tìm thấy học viên hoặc dữ liệu không khả dụng.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Bạn không có quyền truy cập.",
                Detail = "Tài khoản của bạn không được phép thực hiện hành động này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("me/workspace-summary")]
    [Authorize(Policy = "assignments.assignments.read")]
    public async Task<IActionResult> GetWorkspaceSummary([FromQuery] Guid? subjectId,
        [FromServices] IGetStudentWorkspaceSummaryUseCase useCase, CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null, [FromQuery] bool? history = null)
    {
        var result = classId.HasValue || history.HasValue ? await useCase.ExecuteAsync(subjectId, classId, history, cancellationToken)
            : await useCase.ExecuteAsync(subjectId, cancellationToken);
        if (result is null) return NotFound(new ProblemDetails
        {
            Status = 404, Title = "Không tìm thấy dữ liệu học sinh.",
            Extensions = { ["errorCode"] = ErrorCodes.ResourceNotFound }
        });
        return Ok(new { Data = result, Meta = new MetaDto
        {
            TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
            Timestamp = _timeProvider.GetUtcNow().UtcDateTime
        } });
    }

    [HttpGet("me/academic-context")]
    [Authorize(Policy = "dashboards.student.read_own")]
    public async Task<IActionResult> GetAcademicContext([FromServices] ITenantContext tenant,
        [FromServices] StudentAcademicScopeReader reader, [FromQuery] Guid? subjectId,
        [FromQuery] Guid? classId, [FromQuery] bool history, CancellationToken ct)
    {
        if (!tenant.IsResolved || tenant.CenterId is null || tenant.UserId is null || tenant.Role != nameof(UserRole.Student)) return NotFound();
        var scope = await reader.ReadAsync(tenant.CenterId.Value, tenant.UserId.Value, subjectId, classId, history, ct);
        return scope is null ? NotFound(new ProblemDetails { Status = 404, Title = "Lớp không thuộc phạm vi học tập của bạn." }) :
            Ok(new { Data = scope.Context, Meta = new MetaDto { TraceId = HttpContext.TraceIdentifier, Timestamp = _timeProvider.GetUtcNow().UtcDateTime } });
    }

    [HttpGet("me/dashboard")]
    // Academic context is read-only: students never select an unapplied curriculum.
    [Authorize(Policy = "dashboards.student.read_own")]
    public async Task<IActionResult> GetStudentDashboard(
        [FromQuery] Guid? subjectId,
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null, [FromQuery] bool history = false)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;

        var result = classId.HasValue || history
            ? await _getStudentDashboardUseCase.ExecuteAsync(subjectId, classId, history, cancellationToken)
            : await _getStudentDashboardUseCase.ExecuteAsync(subjectId, cancellationToken);
        if (result.IsSuccess)
        {
            return Ok(new StudentDashboardResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = traceId,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = result.ErrorMessage ?? "Không tìm thấy thông tin bảng điều khiển.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ResourceNotFound }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = result.ErrorMessage ?? "Bạn không có quyền truy cập bảng điều khiển này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ForbiddenResource }
            });
        }

        return BadRequest(new ProblemDetails
        {
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
            Status = StatusCodes.Status400BadRequest,
            Title = "Dữ liệu không hợp lệ.",
            Detail = result.ErrorMessage ?? "Yêu cầu không hợp lệ.",
            Instance = HttpContext.Request.Path,
            Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode ?? ErrorCodes.ValidationFailed }
        });
    }

    [HttpGet("me/twin")]
    [Authorize(Policy = "twin.student.read_own")]
    public async Task<IActionResult> GetStudentTwin(
        [FromQuery] Guid subjectId,
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null,
        [FromQuery] bool history = false)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        if (subjectId == Guid.Empty)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu không hợp lệ.",
                Detail = "Mã môn học (subjectId) không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ValidationFailed }
            });
        }

        var result = await _getStudentTwinUseCase.ExecuteAsync(subjectId, classId, history, cancellationToken);
        if (result.IsSuccess)
        {
            return Ok(new StudentTwinResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = traceId,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = result.ErrorMessage ?? "Không tìm thấy thông tin Digital Twin.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ResourceNotFound }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = result.ErrorMessage ?? "Bạn không có quyền truy cập Digital Twin này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ForbiddenResource }
            });
        }

        return BadRequest(new ProblemDetails
        {
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
            Status = StatusCodes.Status400BadRequest,
            Title = "Dữ liệu không hợp lệ.",
            Detail = result.ErrorMessage ?? "Yêu cầu không hợp lệ.",
            Instance = HttpContext.Request.Path,
            Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode ?? ErrorCodes.ValidationFailed }
        });
    }

    [HttpGet("me/twin/history")]
    [Authorize(Policy = "twin.student.read_own")]
    public async Task<IActionResult> GetStudentTwinHistory(
        [FromQuery] Guid? subjectId,
        [FromQuery] ulong? topicId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null,
        [FromQuery] bool history = false)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await _getStudentTwinHistoryUseCase.ExecuteAsync(subjectId, topicId, from, to, classId, history, cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(new TwinHistoryResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = traceId,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = result.ErrorMessage ?? "Không tìm thấy lịch sử Digital Twin.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ResourceNotFound }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = result.ErrorMessage ?? "Bạn không có quyền truy cập lịch sử Digital Twin này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = ErrorCodes.ForbiddenResource }
            });
        }

        return BadRequest(new ProblemDetails
        {
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
            Status = StatusCodes.Status400BadRequest,
            Title = "Dữ liệu không hợp lệ.",
            Detail = result.ErrorMessage ?? "Yêu cầu không hợp lệ.",
            Instance = HttpContext.Request.Path,
            Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode ?? ErrorCodes.ValidationFailed }
        });
    }
}
