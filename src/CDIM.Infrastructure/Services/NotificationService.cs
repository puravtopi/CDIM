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

    // A notification belongs to a client through its package or its file run. Restricted users only get their own clients' entries.
    private const string Joins = """
        FROM Notifications n
        LEFT JOIN ClientPackages cp ON cp.ClientPackageId = n.ClientPackageId
        LEFT JOIN FileRuns       fr ON fr.FileRunId       = n.FileRunId
        LEFT JOIN Clients         c ON c.ClientId = COALESCE(cp.ClientId, fr.ClientId)
        """;

    private static string ScopeSql(NotificationScope? scope) =>
        scope == null || scope.Unrestricted ? "" :
        scope.None || scope.Clients.Count == 0 ? " AND 1 = 0" :
        " AND c.Name IN @scopeClients";

    public async Task<IEnumerable<AppNotification>> GetRecentAsync(int take = 20, NotificationScope? scope = null)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            var rows = await conn.QueryAsync<AppNotification>(
                $"SELECT n.* {Joins} WHERE 1=1{ScopeSql(scope)} ORDER BY n.CreatedAt DESC, n.NotificationId DESC LIMIT @take",
                new { take = Math.Clamp(take, 1, 100), scopeClients = scope?.Clients ?? new List<string>() });
            return rows.ToList();
        }
        catch { return Enumerable.Empty<AppNotification>(); }
    }

    public async Task<(IReadOnlyList<AppNotification> Items, int Total)> GetPagedAsync(int page, int pageSize, string? severity = null, bool unreadOnly = false, string? search = null, NotificationScope? scope = null)
    {
        try
        {
            page     = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);
            var where = "WHERE 1=1" + (string.IsNullOrWhiteSpace(severity) ? "" : " AND n.Severity = @severity") + (unreadOnly ? " AND n.IsRead = 0" : "")
                        + (string.IsNullOrWhiteSpace(search) ? "" : " AND (n.Title LIKE @like OR n.Message LIKE @like OR n.Source LIKE @like)")
                        + ScopeSql(scope);
            var like = "%" + (search ?? "").Trim() + "%";
            var scopeClients = scope?.Clients ?? new List<string>();
            using var conn = await _db.CreateAsync();
            var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) {Joins} {where}", new { severity, like, scopeClients });
            var rows  = await conn.QueryAsync<AppNotification>(
                $"SELECT n.* {Joins} {where} ORDER BY n.CreatedAt DESC, n.NotificationId DESC LIMIT @take OFFSET @skip",
                new { severity, like, scopeClients, take = pageSize, skip = (page - 1) * pageSize });
            return (rows.ToList(), total);
        }
        catch { return (new List<AppNotification>(), 0); }
    }

    public async Task<int> GetUnreadCountAsync(NotificationScope? scope = null)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            return await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) {Joins} WHERE n.IsRead = 0{ScopeSql(scope)}",
                new { scopeClients = scope?.Clients ?? new List<string>() });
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

    public async Task MarkAllReadAsync(NotificationScope? scope = null)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            if (scope == null || scope.Unrestricted)
            {
                await conn.ExecuteAsync("UPDATE Notifications SET IsRead = 1 WHERE IsRead = 0");
                return;
            }
            // only the entries this user can see
            await conn.ExecuteAsync(
                $"UPDATE Notifications SET IsRead = 1 WHERE IsRead = 0 AND NotificationId IN (SELECT NotificationId FROM (SELECT n.NotificationId {Joins} WHERE 1=1{ScopeSql(scope)}) x)",
                new { scopeClients = scope.Clients });
        }
        catch { /* ignore */ }
    }
}
