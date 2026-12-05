using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EduTwin.API.Controllers;
using EduTwin.BLL.Organization;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.Organization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Organization;

public class ClassesControllerTests
{
    private readonly Mock<IListClassesUseCase> _mockListClassesUseCase;
    private readonly Mock<IGetClassUseCase> _mockGetClassUseCase;
    private readonly Mock<ICreateClassUseCase> _mockCreateClassUseCase;
    private readonly Mock<IUpdateClassUseCase> _mockUpdateClassUseCase;
    private readonly Mock<TimeProvider> _mockTimeProvider;
    private readonly ClassesController _controller;

    public ClassesControllerTests()
    {
        _mockListClassesUseCase = new Mock<IListClassesUseCase>();
        _mockGetClassUseCase = new Mock<IGetClassUseCase>();
        _mockCreateClassUseCase = new Mock<ICreateClassUseCase>();
        _mockUpdateClassUseCase = new Mock<IUpdateClassUseCase>();
        _mockTimeProvider = new Mock<TimeProvider>();

        var utcNow = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _mockTimeProvider.Setup(t => t.GetUtcNow()).Returns(utcNow);

        _controller = new ClassesController(
            _mockListClassesUseCase.Object,
            _mockGetClassUseCase.Object,
            _mockCreateClassUseCase.Object,
            _mockUpdateClassUseCase.Object,
            _mockTimeProvider.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    TraceIdentifier = "test-trace-id"
                }
            }
        };
    }

    [Fact]
    public async Task CreateClass_SubjectChangedConcurrently_Returns409()
    {
        _mockCreateClassUseCase.Setup(x => x.ExecuteAsync(It.IsAny<CreateClassRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassResult.Failure(ErrorCodes.ConcurrencyConflict));
        var result = await _controller.CreateClass(new CreateClassRequest(), CancellationToken.None);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.Equal(ErrorCodes.ConcurrencyConflict, problem.Extensions["errorCode"]);
    }

    [Fact]
    public async Task UpdateClass_InactiveSubjectCannotReopen_Returns409()
    {
        _mockUpdateClassUseCase.Setup(x => x.ExecuteAsync(It.IsAny<Guid>(), It.IsAny<UpdateClassRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.InvalidStateTransition));
        var result = await _controller.UpdateClass(Guid.NewGuid(), new UpdateClassRequest(), CancellationToken.None);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.Equal(ErrorCodes.InvalidStateTransition, problem.Extensions["errorCode"]);
    }

    [Theory]
    [InlineData(ErrorCodes.ClassGradeChangeBlocked)]
    [InlineData(ErrorCodes.ClassTeacherIncompatible)]
    public async Task UpdateClass_Constraint_ReturnsActionable400(string code)
    {
        _mockUpdateClassUseCase.Setup(x => x.ExecuteAsync(It.IsAny<Guid>(), It.IsAny<UpdateClassRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(code));
        var result = await _controller.UpdateClass(Guid.NewGuid(), new UpdateClassRequest(), CancellationToken.None);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Equal(code, problem.Extensions["errorCode"]);
        Assert.False(string.IsNullOrWhiteSpace(problem.Detail));
    }

    [Fact]
    public async Task Controller_SuccessMetaContainsTraceIdAndTimestamp()
    {
        var query = new ClassListQuery { Page = 2, PageSize = 10 };
        var cancellationToken = new CancellationToken();
        var data = new List<ClassDto> {
            new ClassDto
            {
                ClassId = "class-1",
                ClassName = "Class 1",
                AcademicYear = "2026-2027",
                Subject = new ClassSubjectDto { SubjectId = "sub-1", SubjectName = "Math" },
                Teacher = new ClassTeacherDto { TeacherId = "teach-1", DisplayName = "John" },
                Status = "Active",
                RowVersion = "1"
            }
        };
        var totalItems = 25;
        var totalPages = 3;

        var successResult = ListClassesResult.Success(data, totalItems, totalPages);

        _mockListClassesUseCase
            .Setup(u => u.ExecuteAsync(query, cancellationToken))
            .ReturnsAsync(successResult);

        var result = await _controller.ListClasses(query, cancellationToken);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ClassListResponse>(okResult.Value);

        Assert.NotNull(response.Meta);
        Assert.Equal(2, response.Meta.Page);
        Assert.Equal(10, response.Meta.PageSize);
        Assert.Equal(25, response.Meta.TotalItems);
        Assert.Equal(3, response.Meta.TotalPages);

        Assert.False(string.IsNullOrWhiteSpace(response.Meta.TraceId));
        Assert.Equal("test-trace-id", response.Meta.TraceId);

        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), response.Meta.Timestamp);
    }

    [Fact]
    public async Task Controller_PassesCancellationToken()
    {
        var query = new ClassListQuery();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        _mockListClassesUseCase
            .Setup(u => u.ExecuteAsync(query, cts.Token))
            .ReturnsAsync(ListClassesResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.ListClasses(query, cts.Token);

        _mockListClassesUseCase.Verify(u => u.ExecuteAsync(query, cts.Token), Times.Once);
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetClass_Controller_SuccessMetaContainsTraceIdAndTimestamp()
    {
        var classId = Guid.NewGuid();
        var cancellationToken = new CancellationToken();
        var data = new ClassDto
        {
            ClassId = "class-1",
            ClassName = "Class 1",
            AcademicYear = "2026-2027",
            Subject = new ClassSubjectDto { SubjectId = "sub-1", SubjectName = "Math" },
            Teacher = new ClassTeacherDto { TeacherId = "teach-1", DisplayName = "John" },
            Status = "Active",
            RowVersion = "1"
        };

        var successResult = GetClassResult.Success(data);

        _mockGetClassUseCase
            .Setup(u => u.ExecuteAsync(classId, cancellationToken))
            .ReturnsAsync(successResult);

        var result = await _controller.GetClass(classId, cancellationToken);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var responseType = okResult.Value!.GetType();

        var returnedData = responseType.GetProperty("Data")!.GetValue(okResult.Value) as ClassDto;
        Assert.NotNull(returnedData);
        Assert.Equal(data.ClassId, returnedData.ClassId);
        Assert.Equal(data.ClassName, returnedData.ClassName);
        Assert.Equal(data.AcademicYear, returnedData.AcademicYear);
        Assert.Equal(data.Status, returnedData.Status);

        var meta = responseType.GetProperty("Meta")!.GetValue(okResult.Value) as EduTwin.Contracts.IdentityAndTenancy.MetaDto;
        Assert.NotNull(meta);
        Assert.False(string.IsNullOrWhiteSpace(meta.TraceId));
        Assert.Equal("test-trace-id", meta.TraceId);
        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), meta.Timestamp);
    }

    [Fact]
    public async Task GetClass_Controller_NotFound_ReturnsNotFoundObjectResult()
    {
        var classId = Guid.NewGuid();

        _mockGetClassUseCase
            .Setup(u => u.ExecuteAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GetClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.GetClass(classId, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetClass_Controller_MapsForbiddenResult()
    {
        var classId = Guid.NewGuid();

        _mockGetClassUseCase
            .Setup(u => u.ExecuteAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GetClassResult.Failure(ErrorCodes.ForbiddenResource));

        var result = await _controller.GetClass(classId, CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
    }

    [Fact]
    public async Task GetClass_Controller_UnexpectedErrorCode_ThrowsInvalidOperationException()
    {
        var classId = Guid.NewGuid();

        _mockGetClassUseCase
            .Setup(u => u.ExecuteAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GetClassResult.Failure("UNKNOWN_CODE"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.GetClass(classId, CancellationToken.None));
    }

    [Fact]
    public async Task GetClass_Controller_PassesCancellationToken()
    {
        var classId = Guid.NewGuid();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        _mockGetClassUseCase
            .Setup(u => u.ExecuteAsync(classId, cts.Token))
            .ReturnsAsync(GetClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.GetClass(classId, cts.Token);

        _mockGetClassUseCase.Verify(u => u.ExecuteAsync(classId, cts.Token), Times.Once);
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task CreateClass_Controller_Success_Returns201Created()
    {
        var request = new CreateClassRequest { ClassName = "Class 1", AcademicYear = "2026", SubjectId = Guid.NewGuid(), TeacherId = Guid.NewGuid() };
        var cancellationToken = new CancellationToken();
        var data = new ClassDto
        {
            ClassId = "class-1",
            ClassName = "Class 1",
            AcademicYear = "2026",
            Subject = new ClassSubjectDto { SubjectId = "sub-1", SubjectName = "Math" },
            Teacher = new ClassTeacherDto { TeacherId = "teach-1", DisplayName = "John" },
            Status = "Active",
            RowVersion = "1",
            StudentCount = 0
        };

        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, cancellationToken))
            .ReturnsAsync(CreateClassResult.Success(data));

        var result = await _controller.CreateClass(request, cancellationToken);

        var createdResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, createdResult.StatusCode);

        var responseType = createdResult.Value!.GetType();
        var returnedData = responseType.GetProperty("Data")!.GetValue(createdResult.Value) as ClassDto;
        Assert.NotNull(returnedData);
        Assert.Equal(data.ClassId, returnedData.ClassId);

        var meta = responseType.GetProperty("Meta")!.GetValue(createdResult.Value) as EduTwin.Contracts.IdentityAndTenancy.MetaDto;
        Assert.NotNull(meta);
        Assert.Equal("test-trace-id", meta.TraceId);
        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), meta.Timestamp);
    }

    [Fact]
    public async Task CreateClass_Controller_ValidationFailed_ReturnsBadRequest()
    {
        var request = new CreateClassRequest();
        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassResult.Failure(ErrorCodes.ValidationFailed));

        var result = await _controller.CreateClass(request, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(badRequest.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
    }

    [Fact]
    public async Task CreateClass_Controller_NotFound_ReturnsNotFound()
    {
        var request = new CreateClassRequest();
        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.CreateClass(request, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(notFound.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
    }

    [Fact]
    public async Task CreateClass_Controller_Duplicate_ReturnsConflict()
    {
        var request = new CreateClassRequest();
        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassResult.Failure(ErrorCodes.DuplicateResource));

        var result = await _controller.CreateClass(request, CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
    }

    [Fact]
    public async Task CreateClass_Controller_UnexpectedErrorCode_Throws()
    {
        var request = new CreateClassRequest();
        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.CreateClass(request, CancellationToken.None));
    }

    [Fact]
    public async Task CreateClass_Controller_PassesCancellationToken()
    {
        var request = new CreateClassRequest();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        _mockCreateClassUseCase
            .Setup(u => u.ExecuteAsync(request, cts.Token))
            .ReturnsAsync(CreateClassResult.Failure(ErrorCodes.ValidationFailed));

        await _controller.CreateClass(request, cts.Token);

        _mockCreateClassUseCase.Verify(u => u.ExecuteAsync(request, cts.Token), Times.Once);
    }

    [Fact]
    public async Task UpdateClass_Controller_Success_Returns200Ok()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest { ClassName = "Class 1", TeacherId = Guid.NewGuid(), Status = ClassStatus.Active, RowVersion = "1" };
        var cancellationToken = new CancellationToken();
        var data = new ClassDto
        {
            ClassId = classId.ToString(),
            ClassName = "Class 1",
            AcademicYear = "2026",
            Subject = new ClassSubjectDto { SubjectId = "sub-1", SubjectName = "Math" },
            Teacher = new ClassTeacherDto { TeacherId = "teach-1", DisplayName = "John" },
            Status = "Active",
            RowVersion = "2",
            StudentCount = 0
        };

        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, cancellationToken))
            .ReturnsAsync(UpdateClassResult.Success(data));

        var result = await _controller.UpdateClass(classId, request, cancellationToken);

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);

        var responseType = okResult.Value!.GetType();
        var returnedData = responseType.GetProperty("Data")!.GetValue(okResult.Value) as ClassDto;
        Assert.NotNull(returnedData);
        Assert.Equal(data.ClassId, returnedData.ClassId);

        var meta = responseType.GetProperty("Meta")!.GetValue(okResult.Value) as EduTwin.Contracts.IdentityAndTenancy.MetaDto;
        Assert.NotNull(meta);
        Assert.Equal("test-trace-id", meta.TraceId);
        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), meta.Timestamp);
    }

    [Fact]
    public async Task UpdateClass_Controller_ValidationFailed_ReturnsBadRequest()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.ValidationFailed));

        var result = await _controller.UpdateClass(classId, request, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(badRequest.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
    }

    [Fact]
    public async Task UpdateClass_Controller_NotFound_ReturnsNotFound()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.UpdateClass(classId, request, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(notFound.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
    }

    [Fact]
    public async Task UpdateClass_Controller_Duplicate_ReturnsConflict()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.DuplicateResource));

        var result = await _controller.UpdateClass(classId, request, CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
    }

    [Fact]
    public async Task UpdateClass_Controller_ConcurrencyConflict_ReturnsConflict()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.ConcurrencyConflict));

        var result = await _controller.UpdateClass(classId, request, CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
    }

    [Fact]
    public async Task UpdateClass_Controller_UnexpectedErrorCode_Throws()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateClassResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.UpdateClass(classId, request, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateClass_Controller_PassesCancellationToken()
    {
        var classId = Guid.NewGuid();
        var request = new UpdateClassRequest();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        _mockUpdateClassUseCase
            .Setup(u => u.ExecuteAsync(classId, request, cts.Token))
            .ReturnsAsync(UpdateClassResult.Failure(ErrorCodes.ValidationFailed));

        await _controller.UpdateClass(classId, request, cts.Token);

        _mockUpdateClassUseCase.Verify(u => u.ExecuteAsync(classId, request, cts.Token), Times.Once);
    }

    [Fact]
    public async Task AddStudents_Controller_Success_Returns200OK()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest { StudentIds = new[] { Guid.NewGuid() } };
        var cancellationToken = new CancellationToken();

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        var dto = new AddStudentsToClassDto { ClassId = classId.ToString(), AddedCount = 1, AlreadyMemberCount = 0 };
        mockUseCase.Setup(u => u.ExecuteAsync(classId, request, cancellationToken))
            .ReturnsAsync(AddStudentsToClassResult.Success(dto));

        var result = await _controller.AddStudents(classId, request, mockUseCase.Object, cancellationToken);
        var objectResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, objectResult.StatusCode);

        var responseType = objectResult.Value!.GetType();

        var returnedData =
            responseType.GetProperty("Data")!.GetValue(objectResult.Value)
            as AddStudentsToClassDto;

        Assert.NotNull(returnedData);
        Assert.Equal(dto.ClassId, returnedData.ClassId);
        Assert.Equal(dto.AddedCount, returnedData.AddedCount);
        Assert.Equal(dto.AlreadyMemberCount, returnedData.AlreadyMemberCount);

        var meta =
            responseType.GetProperty("Meta")!.GetValue(objectResult.Value)
            as EduTwin.Contracts.IdentityAndTenancy.MetaDto;

        Assert.NotNull(meta);
        Assert.Equal("test-trace-id", meta.TraceId);
        Assert.Equal(
            new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            meta.Timestamp);
    }
    [Fact]
    public async Task AddStudents_Controller_ValidationFailed_ReturnsBadRequest()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest { StudentIds = new[] { Guid.NewGuid() } };

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AddStudentsToClassResult.Failure(ErrorCodes.ValidationFailed));

        var result = await _controller.AddStudents(classId, request, mockUseCase.Object, CancellationToken.None);
        var objectResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
    }

    [Fact]
    public async Task AddStudents_Controller_Forbidden_Returns403()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest { StudentIds = new[] { Guid.NewGuid() } };

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AddStudentsToClassResult.Failure(ErrorCodes.ForbiddenResource));

        var result = await _controller.AddStudents(classId, request, mockUseCase.Object, CancellationToken.None);
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
    }

    [Fact]
    public async Task AddStudents_Controller_NotFound_Returns404()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest { StudentIds = new[] { Guid.NewGuid() } };

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AddStudentsToClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.AddStudents(classId, request, mockUseCase.Object, CancellationToken.None);
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task AddStudents_Controller_UnexpectedError_Throws()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest { StudentIds = new[] { Guid.NewGuid() } };

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AddStudentsToClassResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.AddStudents(classId, request, mockUseCase.Object, CancellationToken.None));
    }

    [Fact]
    public async Task AddStudents_Controller_PassesExactCancellationToken()
    {
        var classId = Guid.NewGuid();
        var request = new AddStudentsToClassRequest
        {
            StudentIds = new[] { Guid.NewGuid() }
        };

        using var cts = new CancellationTokenSource();
        var exactToken = cts.Token;

        var mockUseCase = new Mock<IAddStudentsToClassUseCase>();
        mockUseCase
            .Setup(u => u.ExecuteAsync(classId, request, exactToken))
            .ReturnsAsync(
                AddStudentsToClassResult.Failure(
                    ErrorCodes.ResourceNotFound));

        await _controller.AddStudents(
            classId,
            request,
            mockUseCase.Object,
            exactToken);

        mockUseCase.Verify(
            u => u.ExecuteAsync(classId, request, exactToken),
            Times.Once);
    }

    [Fact]
    public async Task RemoveStudent_Controller_Success_Returns204NoContent()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var cancellationToken = new CancellationToken();

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, studentId, cancellationToken))
            .ReturnsAsync(RemoveStudentFromClassResult.Success());

        var result = await _controller.RemoveStudent(classId, studentId, mockUseCase.Object, cancellationToken);
        var noContentResult = Assert.IsType<NoContentResult>(result);
        Assert.Equal(StatusCodes.Status204NoContent, noContentResult.StatusCode);
    }

    [Fact]
    public async Task RemoveStudent_Controller_Forbidden_Returns403()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(RemoveStudentFromClassResult.Failure(ErrorCodes.ForbiddenResource));

        var result = await _controller.RemoveStudent(classId, studentId, mockUseCase.Object, CancellationToken.None);
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal(ErrorCodes.ForbiddenResource, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task RemoveStudent_Controller_NotFound_Returns404()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(RemoveStudentFromClassResult.Failure(ErrorCodes.ResourceNotFound));

        var result = await _controller.RemoveStudent(classId, studentId, mockUseCase.Object, CancellationToken.None);
        var objectResult = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal(ErrorCodes.ResourceNotFound, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task RemoveStudent_Controller_ConcurrencyConflict_Returns409()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(RemoveStudentFromClassResult.Failure(ErrorCodes.ConcurrencyConflict));

        var result = await _controller.RemoveStudent(classId, studentId, mockUseCase.Object, CancellationToken.None);
        var objectResult = Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal(ErrorCodes.ConcurrencyConflict, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task RemoveStudent_Controller_UnexpectedError_Throws()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(RemoveStudentFromClassResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.RemoveStudent(classId, studentId, mockUseCase.Object, CancellationToken.None));
    }

    [Fact]
    public async Task RemoveStudent_Controller_PassesExactCancellationToken()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        using var cts = new CancellationTokenSource();
        var exactToken = cts.Token;

        var mockUseCase = new Mock<IRemoveStudentFromClassUseCase>();
        mockUseCase
            .Setup(u => u.ExecuteAsync(classId, studentId, exactToken))
            .ReturnsAsync(
                RemoveStudentFromClassResult.Failure(
                    ErrorCodes.ResourceNotFound));

        await _controller.RemoveStudent(
            classId,
            studentId,
            mockUseCase.Object,
            exactToken);

        mockUseCase.Verify(
            u => u.ExecuteAsync(classId, studentId, exactToken),
            Times.Once);
    }

    [Fact]
    public void RemoveStudent_Controller_HasExactDeleteRoute()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.RemoveStudent));
        Assert.NotNull(methodInfo);

        var httpDeleteAttr = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpDeleteAttribute), false)
            .Cast<Microsoft.AspNetCore.Mvc.HttpDeleteAttribute>()
            .FirstOrDefault();

        Assert.NotNull(httpDeleteAttr);
        Assert.Equal("{classId:guid}/students/{studentId:guid}", httpDeleteAttr.Template);
    }

    [Fact]
    public void RemoveStudent_Controller_UsesManageMembersPermission()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.RemoveStudent));
        Assert.NotNull(methodInfo);

        var authorizeAttr = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorizeAttr);
        Assert.Equal("organization.classes.manage_members", authorizeAttr.Policy);
    }

    [Fact]
    public void AddStudents_Controller_HasProducesResponseType400()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.AddStudents));
        Assert.NotNull(methodInfo);

        var attrs = methodInfo.GetCustomAttributes(typeof(ProducesResponseTypeAttribute), false)
            .Cast<ProducesResponseTypeAttribute>()
            .ToList();

        Assert.Contains(attrs, a => a.StatusCode == StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void RemoveStudent_Controller_HasExact204_403_404_409_ResponseTypes()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.RemoveStudent));
        Assert.NotNull(methodInfo);

        var statusCodes = methodInfo.GetCustomAttributes(typeof(ProducesResponseTypeAttribute), false)
            .Cast<ProducesResponseTypeAttribute>()
            .Select(a => a.StatusCode)
            .OrderBy(s => s)
            .ToList();

        Assert.Equal(new[] { 204, 403, 404, 409 }, statusCodes);
    }

    [Fact]
    public void RemoveStudent_Controller_DoesNotHaveProducesResponseType400()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.RemoveStudent));
        Assert.NotNull(methodInfo);

        var attrs = methodInfo.GetCustomAttributes(typeof(ProducesResponseTypeAttribute), false)
            .Cast<ProducesResponseTypeAttribute>()
            .ToList();

        Assert.DoesNotContain(attrs, a => a.StatusCode == StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void GetClassStudents_Controller_HasExactGetRoute()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassStudents));
        Assert.NotNull(methodInfo);

        var httpGetAttr = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), false)
            .Cast<Microsoft.AspNetCore.Mvc.HttpGetAttribute>()
            .FirstOrDefault();

        Assert.NotNull(httpGetAttr);
        Assert.Equal("{classId:guid}/students", httpGetAttr.Template);
    }

    [Fact]
    public void GetClassStudents_Controller_UsesReadPermission()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassStudents));
        Assert.NotNull(methodInfo);

        var authorizeAttr = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorizeAttr);
        Assert.Equal("organization.classes.read", authorizeAttr.Policy);
    }

    [Fact]
    public void GetClassStudents_Controller_HasExact200_400_403_404_ResponseTypes()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassStudents));
        Assert.NotNull(methodInfo);

        var attrs = methodInfo.GetCustomAttributes(typeof(ProducesResponseTypeAttribute), false)
            .Cast<ProducesResponseTypeAttribute>()
            .ToList();

        var statusCodes = attrs.Select(a => a.StatusCode).OrderBy(s => s).ToList();
        Assert.Equal(new[] { 200, 400, 403, 404 }, statusCodes);

        var attr200 = attrs.Single(a => a.StatusCode == 200);
        Assert.Equal(typeof(StudentListResponse), attr200.Type);
    }

    [Fact]
    public async Task GetClassStudents_Controller_QueryMapping_PassesExactCancellationToken()
    {
        var classId = Guid.NewGuid();
        var query = new ClassStudentListQuery { Page = 2, PageSize = 10, Search = "test", Status = EduTwin.Contracts.IdentityAndTenancy.UserStatus.Active };
        var cancellationToken = new CancellationTokenSource().Token;

        var mockUseCase = new Mock<IListStudentsUseCase>();
        StudentListQuery? capturedQuery = null;
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), cancellationToken))
            .Callback<StudentListQuery, CancellationToken>((q, ct) => capturedQuery = q)
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ResourceNotFound));

        await _controller.GetClassStudents(classId, query, mockUseCase.Object, cancellationToken);

        mockUseCase.Verify(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), cancellationToken), Times.Once);
        Assert.NotNull(capturedQuery);
        Assert.Equal(classId, capturedQuery.ClassId);
        Assert.Equal(2, capturedQuery.Page);
        Assert.Equal(10, capturedQuery.PageSize);
        Assert.Equal("test", capturedQuery.Search);
        Assert.Equal(EduTwin.Contracts.IdentityAndTenancy.UserStatus.Active, capturedQuery.Status);
        Assert.Null(capturedQuery.GradeLevel);
    }

    [Fact]
    public async Task GetClassStudents_Controller_Success_Returns200WithMeta()
    {
        var classId = Guid.NewGuid();
        var query = new ClassStudentListQuery();

        var mockUseCase = new Mock<IListStudentsUseCase>();
        var students = new List<StudentDto> { new StudentDto { StudentId = Guid.NewGuid(), Username = "u", FullName = "A", GradeLevel = 10, Status = "Active", RowVersion = "1", ActiveClassCount = 1 } };
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Success(students, 1, 1));

        var result = await _controller.GetClassStudents(classId, query, mockUseCase.Object, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<StudentListResponse>(okResult.Value);

        Assert.Equal(students, response.Data);
        Assert.NotNull(response.Meta);
        Assert.Equal(1, response.Meta.Page);
        Assert.Equal(20, response.Meta.PageSize);
        Assert.Equal(1, response.Meta.TotalItems);
        Assert.Equal(1, response.Meta.TotalPages);
        Assert.Equal("test-trace-id", response.Meta.TraceId);
        Assert.Equal(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcDateTime, response.Meta.Timestamp);
    }

    [Fact]
    public async Task GetClassStudents_Controller_EmptyClassId_Returns404AndDoesNotCallUseCase()
    {
        var classId = Guid.Empty;
        var mockUseCase = new Mock<IListStudentsUseCase>();

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/students";

        var result = await _controller.GetClassStudents(classId, new ClassStudentListQuery(), mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problemDetails.Status);
        Assert.Equal(ErrorCodes.ResourceNotFound, problemDetails.Extensions["errorCode"]?.ToString());
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal($"/api/v1/classes/{classId}/students", problemDetails.Instance);

        mockUseCase.Verify(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetClassStudents_Controller_ValidationFailed_Returns400()
    {
        var classId = Guid.NewGuid();
        var mockUseCase = new Mock<IListStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.ValidationFailed());

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/students";

        var result = await _controller.GetClassStudents(classId, new ClassStudentListQuery(), mockUseCase.Object, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, badRequestResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(badRequestResult.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problemDetails.Status);
        Assert.Equal(ErrorCodes.ValidationFailed, problemDetails.Extensions["errorCode"]?.ToString());
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal($"/api/v1/classes/{classId}/students", problemDetails.Instance);
    }

    [Fact]
    public async Task GetClassStudents_Controller_ForbiddenResource_Returns403()
    {
        var classId = Guid.NewGuid();
        var mockUseCase = new Mock<IListStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ForbiddenResource));

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/students";

        var result = await _controller.GetClassStudents(classId, new ClassStudentListQuery(), mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status403Forbidden, problemDetails.Status);
        Assert.Equal(ErrorCodes.ForbiddenResource, problemDetails.Extensions["errorCode"]?.ToString());
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal($"/api/v1/classes/{classId}/students", problemDetails.Instance);
    }

    [Fact]
    public async Task GetClassStudents_Controller_ResourceNotFound_Returns404()
    {
        var classId = Guid.NewGuid();
        var mockUseCase = new Mock<IListStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ResourceNotFound));

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/students";

        var result = await _controller.GetClassStudents(classId, new ClassStudentListQuery(), mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problemDetails.Status);
        Assert.Equal(ErrorCodes.ResourceNotFound, problemDetails.Extensions["errorCode"]?.ToString());
        Assert.True(problemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal($"/api/v1/classes/{classId}/students", problemDetails.Instance);
    }

    [Fact]
    public async Task GetClassStudents_Controller_UnknownError_Throws()
    {
        var classId = Guid.NewGuid();
        var mockUseCase = new Mock<IListStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(It.IsAny<StudentListQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.GetClassStudents(classId, new ClassStudentListQuery(), mockUseCase.Object, CancellationToken.None));
    }

    [Fact]
    public void ClassStudentListQuery_Structure_CompliesWithContract()
    {
        var type = typeof(ClassStudentListQuery);
        var properties = type.GetProperties().Select(p => p.Name).ToList();

        Assert.DoesNotContain("ClassId", properties);
        Assert.DoesNotContain("GradeLevel", properties);

        var instance = new ClassStudentListQuery();
        Assert.Equal(1, instance.Page);
        Assert.Equal(20, instance.PageSize);
    }

    [Fact]
    public void GetClassCandidateStudents_Controller_HasExactGetRoute()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassCandidateStudents));
        Assert.NotNull(methodInfo);

        var httpGetAttr = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), false)
            .Cast<Microsoft.AspNetCore.Mvc.HttpGetAttribute>()
            .FirstOrDefault();

        Assert.NotNull(httpGetAttr);
        Assert.Equal("{classId:guid}/candidate-students", httpGetAttr.Template);
    }

    [Fact]
    public void GetClassCandidateStudents_Controller_RequiresBothManageMembersAndStudentsReadPermissions()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassCandidateStudents));
        Assert.NotNull(methodInfo);

        var authorizeAttrs = methodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .Select(a => a.Policy)
            .ToList();

        Assert.Contains("organization.classes.manage_members", authorizeAttrs);
        Assert.Contains("organization.students.read", authorizeAttrs);
    }

    [Fact]
    public void GetClassCandidateStudents_Controller_HasExact200_400_403_404_ResponseTypes()
    {
        var methodInfo = typeof(ClassesController).GetMethod(nameof(ClassesController.GetClassCandidateStudents));
        Assert.NotNull(methodInfo);

        var attrs = methodInfo.GetCustomAttributes(typeof(ProducesResponseTypeAttribute), false)
            .Cast<ProducesResponseTypeAttribute>()
            .ToList();

        var statusCodes = attrs.Select(a => a.StatusCode).OrderBy(s => s).ToList();
        Assert.Equal(new[] { 200, 400, 403, 404 }, statusCodes);

        var attr200 = attrs.Single(a => a.StatusCode == 200);
        Assert.Equal(typeof(StudentListResponse), attr200.Type);
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_QueryMapping_PassesExactCancellationTokenAndParameters()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery { Page = 3, PageSize = 15, Search = "cand" };
        var cancellationToken = new CancellationTokenSource().Token;

        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, cancellationToken))
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ResourceNotFound));

        await _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, cancellationToken);

        mockUseCase.Verify(u => u.ExecuteAsync(classId, query, cancellationToken), Times.Once);
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_Success_Returns200WithMeta()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery();

        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        var students = new List<StudentDto> { new StudentDto { StudentId = Guid.NewGuid(), Username = "u", FullName = "Candidate", GradeLevel = 10, Status = "Active", RowVersion = "1", ActiveClassCount = 0 } };
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Success(students, 1, 1));

        var result = await _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<StudentListResponse>(okResult.Value);

        Assert.Equal(students, response.Data);
        Assert.NotNull(response.Meta);
        Assert.Equal(1, response.Meta.Page);
        Assert.Equal(20, response.Meta.PageSize);
        Assert.Equal(1, response.Meta.TotalItems);
        Assert.Equal(1, response.Meta.TotalPages);
        Assert.Equal("test-trace-id", response.Meta.TraceId);
        Assert.Equal(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcDateTime, response.Meta.Timestamp);
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_EmptyClassId_Returns404AndDoesNotCallUseCase()
    {
        var classId = Guid.Empty;
        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/candidate-students";

        var result = await _controller.GetClassCandidateStudents(classId, new CandidateStudentListQuery(), mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problemDetails.Status);
        Assert.Equal(ErrorCodes.ResourceNotFound, problemDetails.Extensions["errorCode"]?.ToString());

        mockUseCase.Verify(u => u.ExecuteAsync(It.IsAny<Guid>(), It.IsAny<CandidateStudentListQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_ValidationFailed_Returns400()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery();
        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.ValidationFailed());

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/candidate-students";

        var result = await _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, badRequestResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(badRequestResult.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problemDetails.Status);
        Assert.Equal(ErrorCodes.ValidationFailed, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_ForbiddenResource_Returns403()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery();
        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ForbiddenResource));

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/candidate-students";

        var result = await _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status403Forbidden, problemDetails.Status);
        Assert.Equal(ErrorCodes.ForbiddenResource, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_ResourceNotFound_Returns404()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery();
        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure(ErrorCodes.ResourceNotFound));

        _controller.ControllerContext.HttpContext.Request.Path = $"/api/v1/classes/{classId}/candidate-students";

        var result = await _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, CancellationToken.None);

        var objectResult = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
        var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problemDetails.Status);
        Assert.Equal(ErrorCodes.ResourceNotFound, problemDetails.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task GetClassCandidateStudents_Controller_UnknownError_Throws()
    {
        var classId = Guid.NewGuid();
        var query = new CandidateStudentListQuery();
        var mockUseCase = new Mock<IListClassCandidateStudentsUseCase>();
        mockUseCase.Setup(u => u.ExecuteAsync(classId, query, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ListStudentsResult.Failure("UNKNOWN"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.GetClassCandidateStudents(classId, query, mockUseCase.Object, CancellationToken.None));
    }
}
