namespace EduTwin.Contracts.Organization;

public sealed class CenterAcademicReportQuery
{
    public string? AcademicYear { get; set; }
    public Guid? SubjectId { get; set; }
    public Guid? ClassId { get; set; }
    public int? GradeLevel { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? Until { get; set; }
}
public sealed class CenterAcademicReportDto
{
    public string CenterName { get; set; } = "";
    public DateTime GeneratedAt { get; set; }
    public List<CenterReportClassDto> Classes { get; set; } = [];
    public List<CenterReportStudentDto> Students { get; set; } = [];
}
public sealed class CenterReportClassDto
{
    public Guid ClassId { get; set; }
    public string ClassName { get; set; } = "";
    public Guid SubjectId { get; set; }
    public string SubjectName { get; set; } = "";
    public string AcademicYear { get; set; } = "";
    public byte? GradeLevel { get; set; }
    public string Status { get; set; } = "";
    public int StudentCount { get; set; }
    public int AssignmentCount { get; set; }
}
public sealed class CenterReportStudentDto
{
    public Guid ClassId { get; set; }
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = "";
    public string Username { get; set; } = "";
    public int Assigned { get; set; }
    public int Submitted { get; set; }
    public int Overdue { get; set; }
    public int FinalCount { get; set; }
    public decimal FinalScoreTotal { get; set; }
    public decimal? AverageScore => FinalCount == 0 ? null : decimal.Round(FinalScoreTotal / FinalCount, 2);
    public bool NeedsSupport => Overdue > 0 || AverageScore < 5;
}
