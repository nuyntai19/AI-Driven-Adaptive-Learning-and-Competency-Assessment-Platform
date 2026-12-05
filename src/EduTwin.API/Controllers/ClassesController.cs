using System;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.Contracts.Dashboards;
using EduTwin.BLL.Dashboards;
using EduTwin.API.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace EduTwin.API.Controllers;

[Route("api/v1/[controller]")]
[ApiController]
public class ClassesController : ControllerBase
{
    [HttpGet("{classId:guid}/history")]
    [Authorize(Policy = "organization.classes.read")]
    public async Task<IActionResult> History(Guid classId, [FromQuery] int page,
        [FromServices] ClassReportsUseCase reports, CancellationToken ct)
    {
        if (page < 0) return BadRequest();
        var result = await reports.HistoryAsync(classId, page == 0 ? 1 : page, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("{classId:guid}/academic-report")]
    [Authorize(Policy = "organization.classes.read")]
    [Authorize(Policy = "organization.students.read")]
    public async Task<IActionResult> AcademicReport(Guid classId,
        [FromServices] ClassReportsUseCase reports, CancellationToken ct)
    {
        var result = await reports.AcademicAsync(classId, ct);
        return result == null ? NotFound() : Ok(new { Data = result });
    }

    private readonly IListClassesUseCase _listClassesUseCase;
    private readonly IGetClassUseCase _getClassUseCase;
    private readonly ICreateClassUseCase _createClassUseCase;
    private readonly IUpdateClassUseCase _updateClassUseCase;
    private readonly IGetClassDashboardUseCase _getClassDashboardUseCase;
    private readonly TimeProvider _timeProvider;

    public ClassesController(
        IListClassesUseCase listClassesUseCase,
        IGetClassUseCase getClassUseCase,
        ICreateClassUseCase createClassUseCase,
        IUpdateClassUseCase updateClassUseCase,
        TimeProvider timeProvider)
        : this(listClassesUseCase, getClassUseCase, createClassUseCase, updateClassUseCase, null!, timeProvider)
    {
    }

    [ActivatorUtilitiesConstructor]
    public ClassesController(
        IListClassesUseCase listClassesUseCase,
        IGetClassUseCase getClassUseCase,
        ICreateClassUseCase createClassUseCase,
        IUpdateClassUseCase updateClassUseCase,
        IGetClassDashboardUseCase getClassDashboardUseCase,
        TimeProvider timeProvider)
    {
        _listClassesUseCase = listClassesUseCase;
        _getClassUseCase = getClassUseCase;
        _createClassUseCase = createClassUseCase;
        _updateClassUseCase = updateClassUseCase;
        _getClassDashboardUseCase = getClassDashboardUseCase;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    [Authorize(Policy = "organization.classes.read")]
    public async Task<IActionResult> ListClasses([FromQuery] ClassListQuery query, CancellationToken cancellationToken)
    {
        var result = await _listClassesUseCase.ExecuteAsync(query, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new ClassListResponse
            {
                Data = result.Data!,
                Meta = new PagedMetaDto
                {
                    Page = query.Page,
                    PageSize = query.PageSize,
                    TotalPages = result.TotalPages,
                    TotalItems = result.TotalItems,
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{classId:guid}")]
    [Authorize(Policy = "organization.classes.read")]
    public async Task<IActionResult> GetClass([FromRoute] Guid classId, CancellationToken cancellationToken)
    {
        var result = await _getClassUseCase.ExecuteAsync(classId, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new
            {
                Data = result.Data!,
                Meta = new EduTwin.Contracts.IdentityAndTenancy.MetaDto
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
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
                Title = "Không có quyền truy cập.",
                Detail = "Bạn không có quyền truy cập tài nguyên này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost]
    [Authorize(Policy = "organization.classes.create")]
    [ProducesResponseType(typeof(object), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateClass([FromBody] CreateClassRequest request, CancellationToken cancellationToken)
    {
        var result = await _createClassUseCase.ExecuteAsync(request, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new
            {
                Data = result.Data!,
                Meta = new EduTwin.Contracts.IdentityAndTenancy.MetaDto
                {
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                }
            };
            return StatusCode(StatusCodes.Status201Created, response);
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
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
                Detail = "Lớp học với tên và năm học này đã tồn tại trong trung tâm.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Dữ liệu môn học vừa thay đổi",
                Detail = "Môn học vừa được cập nhật. Vui lòng tải lại danh sách môn học trước khi tạo lớp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["errorCode"] = result.ErrorCode, ["traceId"] = HttpContext.TraceIdentifier }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPatch("{classId:guid}")]
    [Authorize(Policy = "organization.classes.update")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateClass([FromRoute] Guid classId, [FromBody] UpdateClassRequest request, CancellationToken cancellationToken)
    {
        var result = await _updateClassUseCase.ExecuteAsync(classId, request, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new
            {
                Data = result.Data!,
                Meta = new EduTwin.Contracts.IdentityAndTenancy.MetaDto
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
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
                Detail = "Lớp học với tên và năm học này đã tồn tại trong trung tâm.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode is ErrorCodes.ClassGradeChangeBlocked or ErrorCodes.ClassTeacherIncompatible)
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Thông tin lớp chưa phù hợp.",
                Detail = result.ErrorCode == ErrorCodes.ClassGradeChangeBlocked
                    ? "Không thể đổi hoặc bỏ khối lớp khi còn học sinh khác khối, giáo trình đang áp dụng hoặc bài tập không phù hợp. Hãy xử lý các liên kết trước; không xóa dữ liệu học tập cũ."
                    : "Giáo viên phụ trách phải cùng bộ môn với lớp và đang hoạt động khi được phân công mới.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["errorCode"] = result.ErrorCode, ["traceId"] = HttpContext.TraceIdentifier }
            });

        if (result.ErrorCode == ErrorCodes.InvalidStateTransition)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Không thể cập nhật trạng thái lớp",
                Detail = "Hãy kiểm tra môn học đang hoạt động và các dữ liệu học tập liên quan trước khi cập nhật hoặc mở lại lớp.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["errorCode"] = result.ErrorCode, ["traceId"] = HttpContext.TraceIdentifier }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Lỗi đồng bộ dữ liệu.",
                Detail = "Dữ liệu đã bị thay đổi bởi người khác, vui lòng tải lại trang và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpPost("{classId:guid}/students")]
    [Authorize(Policy = "organization.classes.manage_members")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddStudents(
        [FromRoute] Guid classId,
        [FromBody] AddStudentsToClassRequest request,
        [FromServices] IAddStudentsToClassUseCase useCase,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(classId, request, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new
            {
                Data = result.Data!,
                Meta = new EduTwin.Contracts.IdentityAndTenancy.MetaDto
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

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = "Bạn không có quyền thêm học viên vào lớp học này.",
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.InvalidStateTransition)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Không thể thêm học viên vào lớp học.",
                Detail = result.ErrorMessage ?? "Lớp học đã bị đóng hoặc lưu trữ.",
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
                Title = "Lỗi đồng bộ dữ liệu.",
                Detail = "Dữ liệu đã bị thay đổi bởi người khác, vui lòng tải lại trang và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{classId:guid}/students")]
    [Authorize(Policy = "organization.classes.read")]
    [ProducesResponseType(typeof(StudentListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetClassStudents(
        [FromRoute] Guid classId,
        [FromQuery] ClassStudentListQuery query,
        [FromServices] IListStudentsUseCase useCase,
        CancellationToken cancellationToken)
    {
        ListStudentsResult result;
        if (classId == Guid.Empty)
        {
            result = ListStudentsResult.Failure(ErrorCodes.ResourceNotFound);
        }
        else
        {
            var internalQuery = new StudentListQuery
            {
                ClassId = classId,
                Page = query.Page,
                PageSize = query.PageSize,
                Search = query.Search,
                Status = query.Status
            };

            result = await useCase.ExecuteAsync(internalQuery, cancellationToken);
        }

        if (result.IsSuccess)
        {
            var response = new StudentListResponse
            {
                Data = (IReadOnlyList<StudentDto>)result.Data!,
                Meta = new EduTwin.Contracts.Common.PagedMetaDto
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

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = "Bạn không có quyền xem danh sách học viên của lớp học này.",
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{classId:guid}/candidate-students")]
    [Authorize(Policy = "organization.classes.manage_members")]
    [Authorize(Policy = "organization.students.read")]
    [ProducesResponseType(typeof(StudentListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetClassCandidateStudents(
        [FromRoute] Guid classId,
        [FromQuery] CandidateStudentListQuery query,
        [FromServices] IListClassCandidateStudentsUseCase useCase,
        CancellationToken cancellationToken)
    {
        ListStudentsResult result;
        if (classId == Guid.Empty)
        {
            result = ListStudentsResult.Failure(ErrorCodes.ResourceNotFound);
        }
        else
        {
            result = await useCase.ExecuteAsync(classId, query, cancellationToken);
        }

        if (result.IsSuccess)
        {
            var response = new StudentListResponse
            {
                Data = (IReadOnlyList<StudentDto>)result.Data!,
                Meta = new EduTwin.Contracts.Common.PagedMetaDto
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

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = "Bạn không có quyền xem danh sách học viên khả dụng của lớp học này.",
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpDelete("{classId:guid}/students/{studentId:guid}")]
    [Authorize(Policy = "organization.classes.manage_members")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveStudent(
        [FromRoute] Guid classId,
        [FromRoute] Guid studentId,
        [FromServices] IRemoveStudentFromClassUseCase useCase,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(classId, studentId, cancellationToken);

        if (result.IsSuccess)
        {
            return NoContent();
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = "Bạn không có quyền xóa học viên khỏi lớp học này.",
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
                Detail = "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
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
                Title = "Lỗi đồng bộ dữ liệu.",
                Detail = "Dữ liệu đã bị thay đổi bởi người khác, vui lòng tải lại trang và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier, ["errorCode"] = result.ErrorCode }
            });
        }

        throw new System.InvalidOperationException($"Unexpected error code: {result.ErrorCode}");
    }

    [HttpGet("{classId}/dashboard")]
    [Authorize(Policy = CompositePermissionPolicies.DashboardsClassRead)]
    public async Task<IActionResult> GetClassDashboard(
        [FromRoute] Guid classId,
        [FromQuery] decimal riskThreshold = 70m,
        CancellationToken cancellationToken = default)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await _getClassDashboardUseCase.ExecuteAsync(classId, riskThreshold, cancellationToken);

        if (result.IsSuccess)
        {
            var response = new ClassDashboardResponse
            {
                Data = result.Data!,
                Meta = new MetaDto
                {
                    TraceId = traceId,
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
                Detail = result.ErrorMessage ?? "Không tìm thấy lớp học hoặc dữ liệu.",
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
                Detail = result.ErrorMessage ?? "Bạn không có quyền truy cập bảng điều khiển lớp học này.",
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

    [HttpDelete("{classId:guid}")]
    [Authorize(Policy = "organization.classes.delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteClass(
        [FromRoute] Guid classId,
        [FromQuery] uint? rowVersion,
        [FromServices] IDeleteClassUseCase deleteClassUseCase,
        CancellationToken cancellationToken)
    {
        var traceId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var result = await deleteClassUseCase.ExecuteAsync(classId, rowVersion, traceId, cancellationToken);

        if (result.IsSuccess)
        {
            return NoContent();
        }

        if (result.ErrorCode == ErrorCodes.ResourceNotFound)
        {
            return NotFound(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
                Status = StatusCodes.Status404NotFound,
                Title = "Không tìm thấy dữ liệu.",
                Detail = result.ErrorMessage ?? "Tài nguyên bạn yêu cầu không tồn tại hoặc đã bị xóa.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ForbiddenResource)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
                Status = StatusCodes.Status403Forbidden,
                Title = "Không có quyền truy cập.",
                Detail = result.ErrorMessage ?? "Bạn không có quyền xóa lớp học này.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.InvalidStateTransition)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Không thể xóa lớp học có dữ liệu liên kết.",
                Detail = result.ErrorMessage ?? "Lớp học đã có thành viên, giáo trình hoặc bài tập. Vui lòng chuyển trạng thái lớp sang Lưu trữ.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode }
            });
        }

        if (result.ErrorCode == ErrorCodes.ConcurrencyConflict)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
                Status = StatusCodes.Status409Conflict,
                Title = "Lỗi đồng bộ dữ liệu.",
                Detail = "Dữ liệu đã bị thay đổi bởi người khác, vui lòng tải lại trang và thử lại.",
                Instance = HttpContext.Request.Path,
                Extensions = { ["traceId"] = traceId, ["errorCode"] = result.ErrorCode }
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
