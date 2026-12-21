using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Data;
using Dapper;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

public class NotificationService : INotificationService
{
    private readonly IDbConnectionFactory _db;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(IDbConnectionFactory db, ILogger<NotificationService> logger)
    {
        _db = db;
        _logger = logger;
    }

    private static string Cut(string? s, int max) => s is null ? string.Empty : (s.Length <= max ? s : s[..max]);

    public async Task AddAsync(string severity, string title, string? message = null, int? clientPackageId = null,
                               int? fileRunId = null, string? source = null, string? link = null)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            await conn.ExecuteAsync("""
                INSERT INTO Notifications (ClientPackageId, FileRunId, Severity, Title, Message, Source, Link, CreatedAt, IsRead)
                VALUES (@clientPackageId, @fileRunId, @severity, @title, @message, @source, @link, @at, 0)
                """,
                new
                {
                    clientPackageId, fileRunId,
                    severity = Cut(severity, 10), title = Cut(title, 200), message = Cut(message, 2000),
                    source = Cut(source, 200), link = Cut(link, 300), at = DateTime.UtcNow
                });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification could not be saved (script 015 run?)");
        }
    }

    public async Task<IEnumerable<AppNotification>> GetRecentAsync(int take = 20)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            var rows = await conn.QueryAsync<AppNotification>(
                "SELECT * FROM Notifications ORDER BY CreatedAt DESC, NotificationId DESC LIMIT @take",
                new { take = Math.Clamp(take, 1, 100) });
            return rows.ToList();
        }
        catch { return Enumerable.Empty<AppNotification>(); }
    }

    public async Task<(IReadOnlyList<AppNotification> Items, int Total)> GetPagedAsync(int page, int pageSize, string? severity = null, bool unreadOnly = false, string? search = null)
    {
        try
        {
            page     = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);
            var where = "WHERE 1=1" + (string.IsNullOrWhiteSpace(severity) ? "" : " AND Severity = @severity") + (unreadOnly ? " AND IsRead = 0" : "")
                        + (string.IsNullOrWhiteSpace(search) ? "" : " AND (Title LIKE @like OR Message LIKE @like OR Source LIKE @like)");
            var like = "%" + (search ?? "").Trim() + "%";
            using var conn = await _db.CreateAsync();
            var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM Notifications {where}", new { severity, like });
            var rows  = await conn.QueryAsync<AppNotification>(
                $"SELECT * FROM Notifications {where} ORDER BY CreatedAt DESC, NotificationId DESC LIMIT @take OFFSET @skip",
                new { severity, like, take = pageSize, skip = (page - 1) * pageSize });
            return (rows.ToList(), total);
        }
        catch { return (new List<AppNotification>(), 0); }
    }

    public async Task<int> GetUnreadCountAsync()
    {
        try
        {
            using var conn = await _db.CreateAsync();
            return await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Notifications WHERE IsRead = 0");
        }
        catch { return 0; }
    }

    public async Task MarkReadAsync(int notificationId)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            await conn.ExecuteAsync("UPDATE Notifications SET IsRead = 1 WHERE NotificationId = @notificationId", new { notificationId });
        }
        catch { /* ignore */ }
    }

    public async Task MarkAllReadAsync()
    {
        try
        {
            using var conn = await _db.CreateAsync();
            await conn.ExecuteAsync("UPDATE Notifications SET IsRead = 1 WHERE IsRead = 0");
        }
        catch { /* ignore */ }
    }
}
