namespace CDIM.Core.Interfaces.Services;

/// <summary>Sends an e-mail. Returns false (never throws) when it could not be sent.</summary>
public interface IEmailSender
{
    Task<bool> SendAsync(string toAddress, string subject, string htmlBody);
}

public class ResetTokenInfo
{
    public bool    Valid       { get; set; }
    /// <summary>Masked address (j***@secova.com) shown on the reset screen.</summary>
    public string? MaskedEmail { get; set; }
}

public class PasswordResetResult
{
    public bool   Success { get; set; }
    public string Message { get; set; } = string.Empty;
}

public interface IPasswordResetService
{
    /// <summary>
    /// Creates a one-time reset link and e-mails it. Always completes quietly so the screen never reveals
    /// whether the address belongs to an account.
    /// </summary>
    Task RequestResetAsync(string email, string baseUrl, string? requestIp);

    Task<ResetTokenInfo> ValidateTokenAsync(string token);

    Task<PasswordResetResult> ResetPasswordAsync(string token, string newPassword);
}
