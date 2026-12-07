using System;

namespace EduTwin.BLL.IdentityAndTenancy;

public sealed record PasswordRecoveryTokenPayload(
    Guid CenterId,
    Guid UserId,
    uint AuthVersion,
    string PasswordHashFingerprint,
    string Nonce);

public interface IPasswordRecoveryTokenProtector
{
    string Protect(PasswordRecoveryTokenPayload payload, TimeSpan lifetime);
    PasswordRecoveryTokenPayload? Unprotect(string token);
}
