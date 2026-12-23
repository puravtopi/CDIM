using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Data;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

/// <summary>
/// SMTP sender. Settings come from appsettings.json ("Email" section). When no Host is configured the message is
/// written to the application log instead, so a reset link can still be copied during development.
/// </summary>
public class SmtpEmailSender : IEmailSender
{
    private readonly IConfiguration _cfg;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IConfiguration cfg, ILogger<SmtpEmailSender> logger) { _cfg = cfg; _logger = logger; }

    public async Task<bool> SendAsync(string toAddress, string subject, string htmlBody)
    {
        var host = _cfg["Email:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogWarning("E-mail is not configured (Email:Host in appsettings.json). Message to {To} - {Subject}:\n{Body}",
                toAddress, subject, Regex.Replace(htmlBody, "<[^>]+>", " "));
            return false;
        }

        try
        {
            int port = int.TryParse(_cfg["Email:Port"], out var p) ? p : 587;
            bool ssl = !string.Equals(_cfg["Email:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase);
            var from = _cfg["Email:FromAddress"];
            if (string.IsNullOrWhiteSpace(from)) from = _cfg["Email:Username"];
            if (string.IsNullOrWhiteSpace(from)) throw new InvalidOperationException("Email:FromAddress is not set.");

            using var client = new SmtpClient(host, port) { EnableSsl = ssl, DeliveryMethod = SmtpDeliveryMethod.Network, Timeout = 20000 };
            var user = _cfg["Email:Username"];
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new NetworkCredential(user, _cfg["Email:Password"]);

            using var msg = new MailMessage
            {
                From = new MailAddress(from, _cfg["Email:FromName"] ?? "CDIM"),
                Subject = subject, Body = htmlBody, IsBodyHtml = true
            };
            msg.To.Add(toAddress);
            await client.SendMailAsync(msg);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "E-mail to {To} could not be sent", toAddress);
            // keep the link usable for a demo / test even when the mail server is not reachable
            _logger.LogWarning("Unsent message to {To} - {Subject}:\n{Body}", toAddress, subject, Regex.Replace(htmlBody, "<[^>]+>", " "));
            return false;
        }
    }
}

public class PasswordResetService : IPasswordResetService
{
    private const int ValidMinutes = 60;
    private const int MaxRequestsPerHour = 3;
    public const int MinPasswordLength = 8;

    private static bool _ready;

    private readonly IDbConnectionFactory _db;
    private readonly IUserRepository _users;
    private readonly IEmailSender _mail;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(IDbConnectionFactory db, IUserRepository users, IEmailSender mail, ILogger<PasswordResetService> logger)
    {
        _db = db; _users = users; _mail = mail; _logger = logger;
    }

    private async Task EnsureTableAsync()
    {
        if (_ready) return;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS PasswordResetToken (
                TokenId     INT AUTO_INCREMENT PRIMARY KEY,
                UserId      INT NOT NULL,
                TokenHash   CHAR(64) NOT NULL,
                CreatedAt   DATETIME NOT NULL,
                ExpiresAt   DATETIME NOT NULL,
                UsedAt      DATETIME NULL,
                RequestIp   VARCHAR(64) NULL,
                UNIQUE KEY UX_PasswordResetToken_Hash (TokenHash),
                INDEX IX_PasswordResetToken_User (UserId, CreatedAt)
            )
            """);
        _ready = true;
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return email;
        return email[0] + new string('*', Math.Min(5, at - 1)) + email[at..];
    }

    // ── 1. request ───────────────────────────────────────────────────────────
    public async Task RequestResetAsync(string email, string baseUrl, string? requestIp)
    {
        try
        {
            await EnsureTableAsync();
            email = (email ?? string.Empty).Trim().ToLowerInvariant();
            if (email.Length == 0) return;

            var user = await _users.GetByEmailAsync(email);          // active accounts only
            if (user is null) { _logger.LogInformation("Password reset requested for an unknown or inactive address."); return; }

            using var conn = await _db.CreateAsync();
            var recent = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM PasswordResetToken WHERE UserId=@u AND CreatedAt > @since",
                new { u = user.UserId, since = DateTime.UtcNow.AddHours(-1) });
            if (recent >= MaxRequestsPerHour)
            {
                _logger.LogWarning("Too many password reset requests for user {UserId}", user.UserId);
                return;
            }

            // only the newest link works
            await conn.ExecuteAsync("UPDATE PasswordResetToken SET UsedAt=@now WHERE UserId=@u AND UsedAt IS NULL",
                new { now = DateTime.UtcNow, u = user.UserId });

            var token = NewToken();
            await conn.ExecuteAsync(
                "INSERT INTO PasswordResetToken (UserId, TokenHash, CreatedAt, ExpiresAt, RequestIp) VALUES (@u,@h,@c,@e,@ip)",
                new { u = user.UserId, h = Hash(token), c = DateTime.UtcNow, e = DateTime.UtcNow.AddMinutes(ValidMinutes), ip = requestIp });

            var link = baseUrl.TrimEnd('/') + "/Auth/ResetPassword?token=" + Uri.EscapeDataString(token);
            var body = $"""
                <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#1f2937;max-width:520px">
                  <h2 style="margin:0 0 12px;color:#00304d">Reset your CDIM password</h2>
                  <p>Hi {WebUtility.HtmlEncode(user.FullName)},</p>
                  <p>We received a request to reset the password for your CDIM account. Click the button below to choose a new one.
                     The link works once and expires in {ValidMinutes} minutes.</p>
                  <p style="margin:22px 0"><a href="{link}" style="background:#00304d;color:#fff;text-decoration:none;padding:11px 22px;border-radius:7px;font-weight:600">Reset password</a></p>
                  <p style="font-size:12px;color:#6b7280">Or paste this address into your browser:<br>{link}</p>
                  <p style="font-size:12px;color:#6b7280">If you did not ask for this, ignore this e-mail - your password stays the same.</p>
                </div>
                """;
            await _mail.SendAsync(user.Email, "Reset your CDIM password", body);
            _logger.LogInformation("Password reset link created for user {UserId}", user.UserId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Password reset request failed");
        }
    }

    // ── 2. check the link ────────────────────────────────────────────────────
    private sealed class TokenRow { public int TokenId { get; set; } public int UserId { get; set; } }

    private async Task<TokenRow?> FindAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        await EnsureTableAsync();
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<TokenRow>(
            "SELECT TokenId, UserId FROM PasswordResetToken WHERE TokenHash=@h AND UsedAt IS NULL AND ExpiresAt > @now",
            new { h = Hash(token.Trim()), now = DateTime.UtcNow });
    }

    public async Task<ResetTokenInfo> ValidateTokenAsync(string token)
    {
        try
        {
            var row = await FindAsync(token);
            if (row == null) return new ResetTokenInfo();
            var user = await _users.GetByIdAsync(row.UserId);
            if (user == null || !user.IsActive) return new ResetTokenInfo();
            return new ResetTokenInfo { Valid = true, MaskedEmail = Mask(user.Email) };
        }
        catch (Exception ex) { _logger.LogError(ex, "Reset link check failed"); return new ResetTokenInfo(); }
    }

    // ── 3. change the password ───────────────────────────────────────────────
    public static string? CheckPolicy(string? pw)
    {
        if (string.IsNullOrEmpty(pw) || pw.Length < MinPasswordLength) return $"Use at least {MinPasswordLength} characters.";
        if (pw.Length > 100)                                           return "Use at most 100 characters.";
        if (!pw.Any(char.IsUpper))                                     return "Add an uppercase letter.";
        if (!pw.Any(char.IsLower))                                     return "Add a lowercase letter.";
        if (!pw.Any(char.IsDigit))                                     return "Add a number.";
        return null;
    }

    public async Task<PasswordResetResult> ResetPasswordAsync(string token, string newPassword)
    {
        var res = new PasswordResetResult();
        try
        {
            var policy = CheckPolicy(newPassword);
            if (policy != null) { res.Message = policy; return res; }

            var row = await FindAsync(token);
            if (row == null) { res.Message = "This reset link is invalid or has expired. Request a new one."; return res; }
            var user = await _users.GetByIdAsync(row.UserId);
            if (user == null || !user.IsActive) { res.Message = "This account is not active."; return res; }

            await _users.UpdatePasswordHashAsync(user.UserId, BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor: 12));

            using (var conn = await _db.CreateAsync())
                await conn.ExecuteAsync("UPDATE PasswordResetToken SET UsedAt=@now WHERE UserId=@u AND UsedAt IS NULL",
                    new { now = DateTime.UtcNow, u = user.UserId });

            _logger.LogInformation("Password changed through reset link for user {UserId}", user.UserId);
            await _mail.SendAsync(user.Email, "Your CDIM password was changed",
                $"<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px\"><p>Hi {WebUtility.HtmlEncode(user.FullName)},</p>" +
                "<p>The password for your CDIM account was just changed. If this was not you, contact your CDIM administrator straight away.</p></div>");

            res.Success = true;
            res.Message = "Your password was changed. You can sign in now.";
            return res;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Password reset failed");
            res.Message = "The password could not be changed. Please try again.";
            return res;
        }
    }
}
