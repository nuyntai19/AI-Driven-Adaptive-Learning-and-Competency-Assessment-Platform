namespace EduTwin.Contracts.IdentityAndTenancy;

public sealed class ForgotPasswordRequest
{
    public string CenterCode { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

public sealed class ConfirmPasswordRecoveryRequest
{
    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}

public sealed class CompletePasswordRecoveryRequest
{
    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}
