namespace EduTwin.Contracts.Organization;

public class TeacherDto
{
    public string TeacherId { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? DateOfBirth { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Email { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Phone { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Department { get; set; }
    public System.Guid? SubjectId { get; set; }
    public string Status { get; set; } = string.Empty;
    public int ClassCount { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public string UserRowVersion { get; set; } = string.Empty;
}
