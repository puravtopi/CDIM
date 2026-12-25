using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface INotificationService
{
    /// <summary>Adds a tray entry. Never throws (a notification must not break the job that raised it).</summary>
    Task AddAsync(string severity, string title, string? message = null, int? clientPackageId = null,
                  int? fileRunId = null, string? source = null, string? link = null);
    Task<IEnumerable<AppNotification>> GetRecentAsync(int take = 20, NotificationScope? scope = null);
    /// <summary>One page of the full notification history (newest first), optionally filtered.</summary>
    Task<(IReadOnlyList<AppNotification> Items, int Total)> GetPagedAsync(int page, int pageSize, string? severity = null, bool unreadOnly = false, string? search = null, NotificationScope? scope = null);
    Task<int> GetUnreadCountAsync(NotificationScope? scope = null);
    Task MarkReadAsync(int notificationId);
    Task MarkAllReadAsync(NotificationScope? scope = null);
}
