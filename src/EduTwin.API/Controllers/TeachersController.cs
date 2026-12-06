using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;

namespace EduTwin.API.Controllers;

[ApiController]
[Route("api/v1/teachers")]
[Authorize]
public class TeachersController : ControllerBase
{
    private readonly IListTeachersUseCase _listTeachersUseCase;
    private readonly IGetTeacherUseCase _getTeacherUseCase;
    private readonly ICreateTeacherUseCase _createTeacherUseCase;
    private readonly IUpdateTeacherUseCase _updateTeacherUseCase;
    private readonly IDeleteTeacherUseCase _deleteTeacherUseCase;
    private readonly IResetAccountPasswordUseCase _resetAccountPasswordUseCase;
    private readonly TimeProvider _timeProvider;

    public TeachersController(
        IListTeachersUseCase listTeachersUseCase,
        IGetTeacherUseCase getTeacherUseCase,
        ICreateTeacherUseCase createTeacherUseCase,
        IUpdateTeacherUseCase updateTeacherUseCase,
        IDeleteTeacherUseCase deleteTeacherUseCase,
        TimeProvider timeProvider)
        : this(
            listTeachersUseCase,
            getTeacherUseCase,
            createTeacherUseCase,
            updateTeacherUseCase,
            deleteTeacherUseCase,
            null!,
            timeProvider)
    {
    }

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public TeachersController(
        IListTeachersUseCase listTeachersUseCase,
        IGetTeacherUseCase getTeacherUseCase,
        ICreateTeacherUseCase createTeacherUseCase,
        IUpdateTeacherUseCase updateTeacherUseCase,
        IDeleteTeacherUseCase deleteTeacherUseCase,
        IResetAccountPasswordUseCase resetAccountPasswordUseCase,
        TimeProvider timeProvider)
    {
        _listTeachersUseCase = listTeachersUseCase;
        _getTeacherUseCase = getTeacherUseCase;
        _createTeacherUseCase = createTeacherUseCase;
        _updateTeacherUseCase = updateTeacherUseCase;
        _deleteTeacherUseCase = deleteTeacherUseCase;
        _resetAccountPasswordUseCase = resetAccountPasswordUseCase;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    [Authorize(Policy = "organization.teachers.read")]
    public async Task<IActionResult> GetTeachers([FromQuery] TeacherListQuery query, CancellationToken cancellationToken)
    {
        var result = await _listTeachersUseCase.ExecuteAsync(query, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new TeacherListResponse
            {
                Data = result.Data ?? new System.Collections.Generic.List<TeacherDto>(),
                Meta = new PagedMetaDto
                {
                    Page = query.Page,
                    PageSize = query.PageSize,
                    TotalItems = result.TotalItems,
                    TotalPages = result.TotalPages,
                    TraceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return Ok(response);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1",
                Title = "Dữ liệu không hợp lệ",
                Status = 400,
                Detail = "Dữ liệu tìm kiếm hoặc phân trang không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ValidationFailed
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = "Tài khoản hoặc trung tâm không tồn tại.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{teacherId:guid}")]
    [Authorize(Policy = "organization.teachers.read")]
    public async Task<IActionResult> GetTeacher([FromRoute] Guid teacherId, CancellationToken cancellationToken)
    {
        var result = await _getTeacherUseCase.ExecuteAsync(teacherId, cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Data);
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(403, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.3",
                Title = "Không có quyền truy cập",
                Status = 403,
                Detail = "Bạn không có quyền xem thông tin tài khoản này.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ForbiddenResource
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = "Giáo viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost]
    [Authorize(Policy = "organization.teachers.create")]
    public async Task<IActionResult> CreateTeacher([FromBody] CreateTeacherRequest request, CancellationToken cancellationToken)
    {
        var result = await _createTeacherUseCase.ExecuteAsync(request, cancellationToken);

        if (result.IsSuccess)
        {
            return CreatedAtAction(
                nameof(GetTeacher),
                new { teacherId = result.Data!.TeacherId },
                result.Data);
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1",
                Title = "Dữ liệu không hợp lệ",
                Status = 400,
                Detail = "Dữ liệu giáo viên cung cấp không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ValidationFailed
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = "Trung tâm quản lý không tồn tại hoặc đã bị khóa.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.DuplicateResource)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8",
                Title = "Dữ liệu đã tồn tại",
                Status = 409,
                Detail = "Tên đăng nhập đã tồn tại trong trung tâm. Vui lòng chọn tên khác.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.DuplicateResource
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPatch("{teacherId:guid}")]
    [Authorize(Policy = "organization.teachers.update")]
    public async Task<IActionResult> UpdateTeacher([FromRoute] Guid teacherId, [FromBody] UpdateTeacherRequest request, CancellationToken cancellationToken)
    {
        var result = await _updateTeacherUseCase.ExecuteAsync(teacherId, request, cancellationToken);
        if (result.ErrorCode == ErrorCodes.ContactInvalid)
            return UnprocessableEntity(new ProblemDetails { Status = 422, Title = "Thông tin liên hệ không hợp lệ",
                Detail = result.ErrorMessage, Extensions = { ["errorCode"] = ErrorCodes.ContactInvalid } });

        if (result.IsSuccess)
        {
            return Ok(result.Data);
        }

        if (result.ErrorCode == ErrorCodes.TeacherSubjectChangeBlocked)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Title = "Chưa thể đổi bộ môn của giáo viên",
                Status = 422,
                Detail = "Không thể đổi bộ môn vì giáo viên còn phụ trách lớp đang hoạt động thuộc môn khác. Vui lòng chuyển giao các lớp này cho giáo viên phù hợp trước khi đổi môn.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.TeacherSubjectChangeBlocked
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ValidationFailed)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1",
                Title = "Dữ liệu không hợp lệ",
                Status = 400,
                Detail = "Dữ liệu cập nhật giáo viên cung cấp không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ValidationFailed
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = "Giáo viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8",
                Title = "Dữ liệu bị lỗi đồng bộ",
                Status = 409,
                Detail = "Dữ liệu đã bị thay đổi bởi một phiên làm việc khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ConcurrencyConflict
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpDelete("{teacherId:guid}")]
    [Authorize(Policy = "organization.teachers.delete")]
    public async Task<IActionResult> DeleteTeacher([FromRoute] Guid teacherId, CancellationToken cancellationToken)
    {
        var result = await _deleteTeacherUseCase.ExecuteAsync(teacherId, cancellationToken);

        if (result.IsSuccess)
        {
            return NoContent();
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = "Giáo viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.InvalidStateTransition)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8",
                Title = "Không thể xóa giáo viên",
                Status = 409,
                Detail = "Giáo viên vẫn còn lớp học đang hoạt động. Vui lòng chuyển giao hoặc đóng lớp học trước khi xóa.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.InvalidStateTransition
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8",
                Title = "Dữ liệu bị lỗi đồng bộ",
                Status = 409,
                Detail = "Dữ liệu đã bị thay đổi bởi một phiên làm việc khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    ["errorCode"] = ErrorCodes.ConcurrencyConflict
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost("{teacherId:guid}/reset-password")]
    [Authorize(Policy = "organization.teachers.reset_password")]
    public async Task<IActionResult> ResetTeacherPassword(
        [FromRoute] Guid teacherId,
        [FromBody] ResetAccountPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await _resetAccountPasswordUseCase.ExecuteAsync(
            teacherId,
            nameof(UserRole.Teacher),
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
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1",
                Title = "Dữ liệu không hợp lệ",
                Status = 400,
                Detail = result.ErrorMessage ?? "Thông tin đặt lại mật khẩu không hợp lệ.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = traceId,
                    ["errorCode"] = ErrorCodes.ValidationFailed
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.4",
                Title = "Không tìm thấy dữ liệu",
                Status = 404,
                Detail = result.ErrorMessage ?? "Giáo viên không tồn tại hoặc không thuộc quyền quản lý của bạn.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = traceId,
                    ["errorCode"] = ErrorCodes.ResourceNotFound
                }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.8",
                Title = "Dữ liệu bị lỗi đồng bộ",
                Status = 409,
                Detail = result.ErrorMessage ?? "Dữ liệu người dùng đã bị thay đổi bởi một phiên làm việc khác. Vui lòng tải lại và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions =
                {
                    ["traceId"] = traceId,
                    ["errorCode"] = ErrorCodes.ConcurrencyConflict
                }
            });
        }

        throw new InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }
}
