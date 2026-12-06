using EduTwin.Contracts.Organization;

namespace EduTwin.BLL.Organization;

public class UpdateTeacherResult
{
    public bool IsSuccess { get; }
    public string? ErrorCode { get; }
    public string? ErrorMessage { get; }
    public TeacherDto? Data { get; }

    private UpdateTeacherResult(bool isSuccess, string? errorCode, TeacherDto? data, string? message = null)
    {
        IsSuccess = isSuccess;
        ErrorCode = errorCode;
        ErrorMessage = message;
        Data = data;
    }

    public static UpdateTeacherResult Success(TeacherDto data) => new(true, null, data);
    public static UpdateTeacherResult Failure(string errorCode, string? message = null) => new(false, errorCode, null, message);
}
