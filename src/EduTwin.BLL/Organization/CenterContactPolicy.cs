using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.Organization;

public static class CenterContactPolicy
{
    public static (string? email,string? phone,string? error) Normalize(string? rawEmail, string? rawPhone, DateOnly? dateOfBirth)
    {
        var email = rawEmail?.Trim().ToLowerInvariant();
        var phone = Regex.Replace(rawPhone ?? "", @"[\s().-]", "");
        if (phone.StartsWith('0')) phone = "+84" + phone[1..];
        if (!string.IsNullOrEmpty(email) && (email.Length>254 || !new EmailAddressAttribute().IsValid(email))) return (null,null,"Email không hợp lệ.");
        if (phone.Length>0 && !Regex.IsMatch(phone, @"^\+[1-9][0-9]{7,14}$")) return (null,null,"SĐT cá nhân không hợp lệ. Dùng số Việt Nam bắt đầu bằng 0 hoặc mã quốc gia có dấu +.");
        if (dateOfBirth > DateOnly.FromDateTime(DateTime.UtcNow)) return (null,null,"Ngày sinh không thể ở tương lai.");
        return (string.IsNullOrEmpty(email)?null:email,phone.Length==0?null:phone,null);
    }
    public static async Task<string?> Conflict(EduTwinDbContext db, Guid? centerId, Guid? exclude,string? email,string? phone,CancellationToken ct)
    {
        var users=db.Users.Where(u=>u.CenterId==centerId && (!exclude.HasValue || u.UserId!=exclude.Value));
        if(email!=null && await users.AnyAsync(u=>u.Email==email,ct)) return "Email đã được sử dụng trong trung tâm.";
        if(phone!=null && await users.AnyAsync(u=>u.Phone==phone,ct)) return "SĐT đã được sử dụng trong trung tâm.";
        return null;
    }

}
