using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Linq.Expressions;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.Contracts.Organization;
using EduTwin.DAL.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.API.Controllers;

public record ContactInput(string? Email, string? Phone, DateOnly? DateOfBirth, string? Version = null);
public record RosterInput(string Username, string Name, int? Grade, string? Subject, string? Classes, ContactInput Contact, List<Guid>? ClassIds = null);
public record RosterBatch(List<RosterInput> Rows, bool Preview);

[ApiController, Route("api/v1/center-accounts"), Authorize]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class CenterAccountsController(EduTwinDbContext db, ITenantContext tenant, ICreateTeacherUseCase teachers, ICreateStudentUseCase students, IAuthorizationService authorization) : ControllerBase
{
    // MySQL cannot map a parameterized Guid collection in an IN expression.
    // Keep explicit equalities in SQL; the caller retains center, grade and lifecycle filters.
    private static Expression<Func<EduTwin.DAL.Organization.Class, bool>> SelectedClasses(IReadOnlyCollection<Guid> ids)
    {
        var parameter = Expression.Parameter(typeof(EduTwin.DAL.Organization.Class), "c");
        var property = Expression.Property(parameter, nameof(EduTwin.DAL.Organization.Class.ClassId));
        Expression body = Expression.Constant(false);
        foreach (var id in ids) body = Expression.OrElse(body, Expression.Equal(property, Expression.Constant(id)));
        return Expression.Lambda<Func<EduTwin.DAL.Organization.Class, bool>>(body, parameter);
    }
    bool Manager => tenant.IsResolved && tenant.Role == "CenterManager" && tenant.CenterId.HasValue && tenant.UserId.HasValue;
    [HttpPost("teachers"), Authorize(Policy="organization.teachers.create")]
    public Task<IActionResult> Teachers(RosterBatch batch, CancellationToken ct) => Import(batch,true,ct);
    [HttpPost("students"), Authorize(Policy="organization.students.create")]
    public Task<IActionResult> Students(RosterBatch batch, CancellationToken ct) => Import(batch,false,ct);

    static (string? email, string? phone, string? error) Normalize(ContactInput input, bool requireAll = false) =>
        CenterContactPolicy.Normalize(input.Email, input.Phone, input.DateOfBirth, requireAll);
    Task<string?> Conflict(Guid? exclude,string? email,string? phone,CancellationToken ct) =>
        CenterContactPolicy.Conflict(db, tenant.CenterId, exclude, email, phone, ct);
    IActionResult Invalid(string detail) => BadRequest(new ProblemDetails {Status=400,Detail=detail});
    async Task<IActionResult> Import(RosterBatch batch,bool teacher,CancellationToken ct)
    {
        if(!Manager) return Forbid();
        if(batch.Rows.Count is <1 or >100) return Invalid("Mỗi lần nhập từ 1 đến 100 dòng.");
        if (!teacher && batch.Rows.Any(r => r?.ClassIds is { Count: > 0 } || !string.IsNullOrWhiteSpace(r?.Classes)) &&
            !(await authorization.AuthorizeAsync(User, null, "organization.classes.manage_members")).Succeeded)
            return Problem(statusCode:403, detail:"Bạn chưa có quyền quản lý thành viên lớp. Hãy để trống cột Tên lớp hoặc bỏ chọn lớp để tạo học sinh chưa xếp lớp.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase); var emails=new HashSet<string>(); var phones=new HashSet<string>();
        var issued=new List<object>();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        int line=1;
        try {
            foreach(var row in batch.Rows) {
                line++;
                if(row?.Contact is null)return Invalid($"Dòng {line}: thiếu thông tin hồ sơ.");
                var username=row.Username?.Trim()??""; var name=row.Name?.Trim()??"";
                IActionResult Fail(string why)=>Invalid($"Dòng {line}: {why}");
                if(username.Length is <1 or >100 || name.Length is <1 or >200) return Fail("Kiểm tra tên đăng nhập và họ tên.");
                if(!names.Add(username) || await db.Users.AnyAsync(u=>u.CenterId==tenant.CenterId && u.Username==username,ct)) return Fail("Tên đăng nhập đã tồn tại hoặc trùng trong tệp.");
                var (email,phone,error)=Normalize(row.Contact, requireAll: true);
                if(error!=null) return Fail(error);
                if(email!=null && !emails.Add(email)) return Fail("Email trùng trong tệp.");
                if(phone!=null && !phones.Add(phone)) return Fail("SĐT trùng trong tệp.");
                if(await Conflict(null,email,phone,ct) is string conflict) return Fail(conflict);
                Guid subject=default; var classIds=new List<Guid>();
                if(teacher) {
                    var code=row.Subject?.Trim();
                    subject=await db.Subjects.Where(s=>s.CenterId==tenant.CenterId && s.IsActive && !s.IsDeleted && s.SubjectCode==code).Select(s=>s.SubjectId).FirstOrDefaultAsync(ct);
                    if(subject==default) return Fail("Mã môn không thuộc một môn đang hoạt động của trung tâm.");
                } else {
                    if(row.Grade is not (10 or 11 or 12)) return Fail("Khối phải là 10, 11 hoặc 12.");
                    if (row.ClassIds is { Count: > 0 } selected)
                    {
                        if (!string.IsNullOrWhiteSpace(row.Classes)) return Fail("Chỉ chọn lớp theo một cách.");
                        classIds = await db.Classes.Where(SelectedClasses(selected)).Where(c => c.CenterId == tenant.CenterId &&
                            !c.IsDeleted && c.Status == ClassStatus.Active && c.LearningScope == ClassLearningScope.Current &&
                            c.GradeLevel == row.Grade).Select(c => c.ClassId).ToListAsync(ct);
                        if (classIds.Count != selected.Count) return Fail("Danh sách lớp đã thay đổi hoặc có lớp không thuộc khối đã chọn. Hãy chọn lại lớp.");
                    }
                    foreach(var label in (row.Classes??"").Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)) {
                        var ids=await db.Classes.Where(c=>c.CenterId==tenant.CenterId && !c.IsDeleted && c.Status==ClassStatus.Active && c.LearningScope==ClassLearningScope.Current && c.GradeLevel==row.Grade && c.ClassName==label).Select(c=>c.ClassId).Take(2).ToListAsync(ct);
                        if(ids.Count!=1 || classIds.Contains(ids[0])) return Fail("Tên lớp không duy nhất, không hoạt động hoặc không cùng khối: "+label);
                        classIds.Add(ids[0]);
                    }
                }
                if(batch.Preview) continue;
                var password=Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)); Guid id;
                if(teacher) {
                    var result=await teachers.ExecuteAsync(new(){Username=username,DisplayName=name,SubjectId=subject,TemporaryPassword=password},ct);
                    if(!result.IsSuccess) return Fail("Không tạo được giáo viên. Kiểm tra tài khoản, môn và cấu hình vai trò.");
                    id=Guid.Parse(result.Data!.TeacherId);
                    (await db.Teachers.SingleAsync(t=>t.TeacherId==id && t.CenterId==tenant.CenterId,ct)).DateOfBirth=row.Contact.DateOfBirth;
                } else {
                    var result=await students.ExecuteAsync(new(){Username=username,FullName=name,GradeLevel=row.Grade!.Value,ClassIds=classIds,TemporaryPassword=password},ct);
                    if(!result.IsSuccess) return Fail(result.ErrorMessage??"Không tạo được học sinh. Kiểm tra tài khoản, lớp và cấu hình vai trò.");
                    id=result.Data!.StudentId;
                    (await db.Students.SingleAsync(s=>s.StudentId==id && s.CenterId==tenant.CenterId,ct)).DateOfBirth=row.Contact.DateOfBirth;
                }
                var user=await db.Users.SingleAsync(u=>u.UserId==id && u.CenterId==tenant.CenterId,ct);
                user.Email=email;user.Phone=phone;
                await db.SaveChangesAsync(ct);
                issued.Add(new {username,temporaryPassword=password});
            }
            await tx.CommitAsync(ct);
            return Ok(new {count=batch.Rows.Count,issued});
        } catch(DbUpdateException ex) when(ex.InnerException?.Message.Contains("Duplicate entry",StringComparison.OrdinalIgnoreCase)==true) {
            return Conflict(new ProblemDetails {Status=409, Detail=$"Dòng {line}: tên đăng nhập, email hoặc SĐT vừa được sử dụng. Không dòng nào được tạo."});
        }
    }

    [HttpGet("students/{id:guid}"),Authorize(Policy="organization.students.read")]
    public Task<IActionResult> ReadStudent(Guid id,CancellationToken ct)=>Profile(id,false,null,ct);
    [HttpGet("teachers/{id:guid}"),Authorize(Policy="organization.teachers.read")]
    public Task<IActionResult> ReadTeacher(Guid id,CancellationToken ct)=>Profile(id,true,null,ct);
    [HttpPut("students/{id:guid}"),Authorize(Policy="organization.students.update")]
    public Task<IActionResult> SaveStudent(Guid id,ContactInput input,CancellationToken ct)=>Profile(id,false,input,ct);
    [HttpPut("teachers/{id:guid}"),Authorize(Policy="organization.teachers.update")]
    public Task<IActionResult> SaveTeacher(Guid id,ContactInput input,CancellationToken ct)=>Profile(id,true,input,ct);
    async Task<IActionResult> Profile(Guid id,bool teacher,ContactInput? input,CancellationToken ct){
        if(!Manager)return Forbid();
        var role=teacher?UserRole.Teacher:UserRole.Student;
        var user=await db.Users.SingleOrDefaultAsync(u=>u.CenterId==tenant.CenterId && u.UserId==id && u.RoleName==role && !u.IsDeleted,ct);
        if(user==null)return NotFound();
        var t=teacher?await db.Teachers.SingleOrDefaultAsync(x=>x.TeacherId==id && x.CenterId==tenant.CenterId && !x.IsDeleted,ct):null;
        var s=teacher?null:await db.Students.SingleOrDefaultAsync(x=>x.StudentId==id && x.CenterId==tenant.CenterId && !x.IsDeleted,ct);
        if(t==null && s==null)return NotFound();
        if(input!=null){
            var (email,phone,error)=Normalize(input);
            if(error!=null)return Invalid(error);
            if(input.Version!=user.RowVersion.ToString())return Conflict(new ProblemDetails{Detail="Hồ sơ đã thay đổi. Hãy mở lại trước khi sửa."});
            if(await Conflict(id,email,phone,ct) is string duplicate)return Invalid(duplicate);
            user.Email=email;user.Phone=phone;user.RowVersion++;user.UpdatedBy=tenant.UserId;user.UpdatedAt=DateTime.UtcNow;
            if(t!=null){t.DateOfBirth=input.DateOfBirth;t.RowVersion++;t.UpdatedBy=tenant.UserId;t.UpdatedAt=user.UpdatedAt;}
            else{s!.DateOfBirth=input.DateOfBirth;s.RowVersion++;s.UpdatedBy=tenant.UserId;s.UpdatedAt=user.UpdatedAt;}
            OrganizationEditAudit.Stage(db, user.CenterId, tenant.UserId!.Value, teacher ? "Teacher" : "Student", id, user.UpdatedAt);
            try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Conflict(new ProblemDetails{Detail="Hồ sơ đã thay đổi. Hãy mở lại."});}
            catch(DbUpdateException ex) when(ex.InnerException?.Message.Contains("Duplicate entry",StringComparison.OrdinalIgnoreCase)==true){return Conflict(new ProblemDetails{Detail="Email hoặc SĐT vừa được dùng cho tài khoản khác."});}
        }
        return Ok(new ContactInput(user.Email,user.Phone,t?.DateOfBirth??s?.DateOfBirth,user.RowVersion.ToString()));
    }
}
