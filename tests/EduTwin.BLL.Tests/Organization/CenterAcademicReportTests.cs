using EduTwin.API.Controllers;
using EduTwin.BLL.Assignments;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.Contracts.Assignments;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.Assignments;
using EduTwin.DAL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Organization;

public class CenterAcademicReportTests
{
    [Fact]
    public void Endpoint_RequiresAllThreePermissions()
    {
        var policies = typeof(CenterReportsController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().Select(a => a.Policy).ToArray();
        Assert.Contains("dashboards.center.read", policies);
        Assert.Contains("organization.classes.read", policies);
        Assert.Contains("organization.students.read", policies);
    }

    [Theory]
    [InlineData("Teacher")]
    [InlineData("Student")]
    [InlineData("PlatformAdmin")]
    public async Task OtherActors_CannotReadCenterReport(string role)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.SetupGet(t => t.IsResolved).Returns(true);
        tenant.SetupGet(t => t.CenterId).Returns(Guid.NewGuid());
        tenant.SetupGet(t => t.Role).Returns(role);
        var db = new EduTwinDbContext(new DbContextOptionsBuilder<EduTwinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, Mock.Of<ITenantIdAccessor>());
        var service = new CenterAcademicReportService(db, tenant.Object, Mock.Of<IAssignmentResultCalculator>(), TimeProvider.System);
        Assert.Null(await service.ExecuteAsync(new(), default));
    }

    [Fact]
    public async Task Snapshot_FiltersDates_IgnoresDrafts_AndUsesOnlyFinalScores()
    {
        var center = Guid.NewGuid(); var subject = Guid.NewGuid(); var cls = Guid.NewGuid(); var student = Guid.NewGuid();
        var tenant = new Mock<ITenantContext>(); tenant.SetupGet(t => t.IsResolved).Returns(true);
        tenant.SetupGet(t => t.CenterId).Returns(center); tenant.SetupGet(t => t.Role).Returns("CenterManager");
        var accessor = new Mock<ITenantIdAccessor>(); accessor.SetupGet(t => t.CenterId).Returns(center);
        await using var db = new EduTwinDbContext(new DbContextOptionsBuilder<EduTwinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, accessor.Object);
        db.Centers.Add(new Center {CenterId=center, CenterCode="A", CenterName="Center A", Timezone="UTC", Status=CenterStatus.Active});
        db.Subjects.Add(new Subject {SubjectId=subject,CenterId=center,SubjectCode="M",SubjectName="Math",IsActive=true});
        db.Classes.Add(new Class {ClassId=cls,CenterId=center,SubjectId=subject,ClassName="Math 10",AcademicYear="2026",GradeLevel=10,Status=ClassStatus.Active});
        var otherCenter = Guid.NewGuid(); var otherClass = Guid.NewGuid(); var otherSubject = Guid.NewGuid();
        db.Centers.Add(new Center {CenterId=otherCenter,CenterCode="B",CenterName="Private B",Timezone="UTC",Status=CenterStatus.Active});
        db.Subjects.Add(new Subject {SubjectId=otherSubject,CenterId=otherCenter,SubjectCode="B",SubjectName="Private subject",IsActive=true});
        db.Classes.Add(new Class {ClassId=otherClass,CenterId=otherCenter,SubjectId=otherSubject,ClassName="Private class",AcademicYear="2026",GradeLevel=10,Status=ClassStatus.Active});
        db.Users.Add(new User {UserId=student,CenterId=center,Username="s",DisplayName="Student",PasswordHash="test",RoleName=UserRole.Student});
        db.Students.Add(new Student {StudentId=student,CenterId=center,FullName="Student",GradeLevel=10});
        db.ClassStudents.Add(new ClassStudent {CenterId=center,ClassId=cls,StudentId=student,Status=ClassStudentStatus.Active});
        var ids = Enumerable.Range(0,4).Select(_ => Guid.NewGuid()).ToArray();
        for(var i=0;i<4;i++) {
            db.Assignments.Add(new Assignment {AssignmentId=ids[i],CenterId=center,ClassId=cls,Title="A"+i,
                Status=i==3 ? AssignmentStatus.Draft : AssignmentStatus.Published, DueAt=new DateTime(2026,1,i==2?4:2,12,0,0,DateTimeKind.Utc)});
            db.AssignmentTargets.Add(new AssignmentTarget {CenterId=center,AssignmentId=ids[i],StudentId=student});
        }
        db.StudentAssignmentProgresses.Add(new StudentAssignmentProgress {CenterId=center,StudentId=student,AssignmentId=ids[0],Status=ProgressStatus.Completed});
        foreach(var entry in db.ChangeTracker.Entries()) foreach(var p in entry.Properties.Where(p=>p.Metadata.ClrType==typeof(DateTime) && p.CurrentValue is DateTime d && d==default)) p.CurrentValue=DateTime.UtcNow;
        await db.SaveChangesAsync();
        var calculator = new Mock<IAssignmentResultCalculator>();
        calculator.Setup(c => c.CalculateForRosterAsync(center,It.IsAny<IReadOnlyCollection<Guid>>(),It.IsAny<IReadOnlyCollection<Guid>>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<(Guid,Guid),AssignmentResultSummaryDto> {
                [(student,ids[0])]=new(){ResultStatus="Final",InternalAwardedScore=0},
                [(student,ids[1])]=new(){ResultStatus="Provisional",InternalAwardedScore=10}
            });
        var service=new CenterAcademicReportService(db,tenant.Object,calculator.Object,TimeProvider.System);
        var result=await service.ExecuteAsync(new(){From=new(2026,1,2),Until=new(2026,1,2)},default);
        Assert.NotNull(result); Assert.Single(result.Classes); Assert.Equal(2,result.Classes[0].AssignmentCount);
        var row=Assert.Single(result.Students); Assert.Equal(2,row.Assigned); Assert.Equal(1,row.Submitted);
        Assert.Equal(1,row.FinalCount); Assert.Equal(0m,row.AverageScore); Assert.True(row.NeedsSupport);
        Assert.Empty((await service.ExecuteAsync(new(){ClassId=Guid.NewGuid()},default))!.Classes);
        Assert.Empty((await service.ExecuteAsync(new(){ClassId=otherClass},default))!.Classes);
        Assert.Empty((await service.ExecuteAsync(new(){SubjectId=otherSubject},default))!.Classes);
        Assert.Empty((await service.ExecuteAsync(new(){GradeLevel=11},default))!.Classes);
        Assert.Empty((await service.ExecuteAsync(new(){AcademicYear="other"},default))!.Classes);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.ExecuteAsync(new(){From=new(2026,2,1),Until=new(2026,1,1)},default));
    }
}
