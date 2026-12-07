using System;
using System.Security.Cryptography;
using System.Text.Json;
using EduTwin.BLL.IdentityAndTenancy;
using Microsoft.AspNetCore.DataProtection;

namespace EduTwin.API.Security;

public sealed class DataProtectionPasswordRecoveryTokenProtector(IDataProtectionProvider provider)
    : IPasswordRecoveryTokenProtector
{
    private readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("EduTwin.Auth.PasswordRecovery.v1").ToTimeLimitedDataProtector();

    public string Protect(PasswordRecoveryTokenPayload payload, TimeSpan lifetime)
    {
        var json = JsonSerializer.Serialize(payload);
        return _protector.Protect(json, lifetime);
    }

    public PasswordRecoveryTokenPayload? Unprotect(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            var json = _protector.Unprotect(token);
            return JsonSerializer.Deserialize<PasswordRecoveryTokenPayload>(json);
        }
        catch (CryptographicException) { return null; }
        catch (FormatException) { return null; }
        catch (JsonException) { return null; }
        catch (ArgumentException) { return null; }
    }
}
