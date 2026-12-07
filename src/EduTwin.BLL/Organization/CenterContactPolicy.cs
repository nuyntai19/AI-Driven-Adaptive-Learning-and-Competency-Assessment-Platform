using System.Text.RegularExpressions;
using EduTwin.DAL.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.Organization;

public static partial class CenterContactPolicy
{
    private static readonly DateOnly MinBirthDate = new(1900, 1, 1);

    [GeneratedRegex(@"^[a-zA-Z0-9_%+-]+(?:\.[a-zA-Z0-9_%+-]+)*@(?:[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,24}$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"^(?:0|\+)[0-9\s().-]+$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex RawPhoneRegex();

    [GeneratedRegex(@"[\s().-]", RegexOptions.CultureInvariant, 200)]
    private static partial Regex PhoneSeparatorRegex();

    [GeneratedRegex(@"^(?:\+84[35789][0-9]{8}|\+(?!84)[1-9][0-9]{7,14})$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex NormalizedPhoneRegex();

    public static (string? email, string? phone, string? error) Normalize(
        string? rawEmail,
        string? rawPhone,
        DateOnly? dateOfBirth,
        bool requireAll = false)
    {
        var email = rawEmail?.Trim().ToLowerInvariant();
        var trimmedPhone = rawPhone?.Trim() ?? string.Empty;

        if (requireAll && !dateOfBirth.HasValue)
            return (null, null, "Ngày sinh là bắt buộc.");
        if (dateOfBirth.HasValue)
        {
            if (dateOfBirth.Value < MinBirthDate)
                return (null, null, "Ngày sinh không hợp lệ.");
            if (dateOfBirth.Value > DateOnly.FromDateTime(DateTime.UtcNow))
                return (null, null, "Ngày sinh không thể ở tương lai.");
        }

        if (string.IsNullOrEmpty(email))
        {
            if (requireAll) return (null, null, "Email là bắt buộc.");
        }
        else if (email.Length > 254 || !EmailRegex().IsMatch(email))
        {
            return (null, null, "Email không hợp lệ.");
        }

        string? normalizedPhone = null;
        if (string.IsNullOrEmpty(trimmedPhone))
        {
            if (requireAll) return (null, null, "SĐT cá nhân là bắt buộc.");
        }
        else
        {
            if (!RawPhoneRegex().IsMatch(trimmedPhone))
                return (null, null, "SĐT cá nhân không hợp lệ. Dùng số di động Việt Nam (ví dụ: 0912345678) hoặc mã quốc gia có dấu +.");

            var compact = PhoneSeparatorRegex().Replace(trimmedPhone, "");
            if (compact.StartsWith('0')) compact = "+84" + compact[1..];
            if (!NormalizedPhoneRegex().IsMatch(compact))
                return (null, null, "SĐT cá nhân không hợp lệ. Dùng số di động Việt Nam (ví dụ: 0912345678) hoặc mã quốc gia có dấu +.");

            normalizedPhone = compact;
        }

        return (string.IsNullOrEmpty(email) ? null : email, normalizedPhone, null);
    }

    public static async Task<string?> Conflict(EduTwinDbContext db, Guid? centerId, Guid? exclude, string? email, string? phone, CancellationToken ct)
    {
        var users = db.Users.Where(u => u.CenterId == centerId && (!exclude.HasValue || u.UserId != exclude.Value));
        if (email != null && await users.AnyAsync(u => u.Email == email, ct)) return "Email đã được sử dụng trong trung tâm.";
        if (phone != null && await users.AnyAsync(u => u.Phone == phone, ct)) return "SĐT đã được sử dụng trong trung tâm.";
        return null;
    }
}
