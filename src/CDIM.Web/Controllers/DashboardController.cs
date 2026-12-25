using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CDIM.Web.Models.ViewModels;
using CDIM.Core.Models;
using CDIM.Core.Interfaces.Services;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.AllStr)]                   // All authenticated roles
public class DashboardController : Controller
{
    private readonly ILogger<DashboardController> _logger;
    private readonly IDashboardService            _dashboardSvc;
    private readonly INotificationService         _notes;

    public DashboardController(
        ILogger<DashboardController> logger,
        IDashboardService            dashboardSvc,
        INotificationService         notes)
    {
        _logger       = logger;
        _dashboardSvc = dashboardSvc;
        _notes        = notes;
    }

    // (previous week-based dashboard, no longer routed)
    private async Task<IActionResult> LegacyIndex()
    {
        ViewData["Title"]    = "Dashboard";
        ViewData["UserRole"] = GetUserRole();

        var data = await _dashboardSvc.GetDashboardAsync();
        var vm   = MapToViewModel(data);

        ViewData["PendingApprovals"] = vm.PendingApprovals;
        return View(vm);
    }

    // GET /Dashboard?clientId=3  — client activity overview (all data from DB)
    public async Task<IActionResult> Index(int? clientId, string? from, string? to, bool all = false)
    {
        ViewData["Title"]    = "Dashboard";
        ViewData["UserRole"] = GetUserRole();

        // default = today's data; a date (or range) shows past days; all=true keeps the old last-30-days view
        DateTime? dFrom = ParseDay(from), dTo = ParseDay(to);
        if (!all && !dFrom.HasValue && !dTo.HasValue) dFrom = dTo = DateTime.UtcNow.Date;
        if (all) dFrom = dTo = null;

        var data = await _dashboardSvc.GetClientDashboardAsync(clientId, dFrom, dTo);

        // Client access: show only the user's clients; fall back to the first permitted one
        var allowedClients = CDIM.Web.Filters.ClientScope.Allowed(User);
        if (allowedClients != null)
        {
            var permitted = data.Clients.Where(c => allowedClients.Contains(c.Name)).ToList();
            if (!allowedClients.Contains(data.ClientName))
            {
                if (permitted.Count > 0)
                    data = await _dashboardSvc.GetClientDashboardAsync(permitted[0].ClientId, dFrom, dTo);
                else
                {
                    data.Rows.Clear();
                    data.ActivePackages.Clear();
                    data.ClientName = string.Empty;
                    data.Total = data.TotalPrev = data.Completed = data.Awaiting = data.Failed = data.Rejected = 0;
                }
            }
            data.Clients = permitted;
        }

        ViewData["PendingApprovals"] = data.Awaiting;
        return View(data);
    }

    private static DateTime? ParseDay(string? s) =>
        DateTime.TryParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;

    // GET /Dashboard/Activity/12 — Process Summary for one activity
    [HttpGet]
    public async Task<IActionResult> Activity(int id)
    {
        var data = await _dashboardSvc.GetActivityDetailAsync(id);
        if (data == null) return NotFound();
        ViewData["Title"]    = $"{data.ActivityId} · {data.ClientName} · {data.PackageName}";
        ViewData["UserRole"] = GetUserRole();
        ViewData["CurrentUser"] = User.Identity?.Name ?? string.Empty;
        return View(data);
    }

    // Which notifications this user may see: the roles that take part in processing, limited to their Client Access
    private CDIM.Core.Models.NotificationScope NoteScope()
    {
        bool takesPart = User.IsInRole("Admin") || User.IsInRole("ProcessManager") || User.IsInRole("PackageManager") || User.IsInRole("Processor");
        var allowed = CDIM.Web.Filters.ClientScope.Allowed(User);
        return new CDIM.Core.Models.NotificationScope
        {
            None         = !takesPart,
            Unrestricted = takesPart && (User.IsInRole("Admin") || allowed == null),
            Clients      = allowed?.ToList() ?? new List<string>(),
        };
    }

    // GET /Dashboard/AllNotifications?page=1&severity=error&unreadOnly=true  - full notification history
    [HttpGet]
    public async Task<IActionResult> AllNotifications(int page = 1, string? severity = null, bool unreadOnly = false, string? search = null, int pageSize = 25)
    {
        ViewData["Title"] = "Notifications";
        if (pageSize != 10 && pageSize != 25 && pageSize != 50 && pageSize != 100) pageSize = 25;
        var (items, total) = await _notes.GetPagedAsync(page, pageSize, severity, unreadOnly, search, NoteScope());
        ViewBag.Items      = items;
        ViewBag.Total      = total;
        ViewBag.Page       = Math.Max(1, page);
        ViewBag.PageSize   = pageSize;
        ViewBag.Severity   = severity ?? string.Empty;
        ViewBag.UnreadOnly = unreadOnly;
        ViewBag.Search     = search ?? string.Empty;
        ViewBag.Unread     = await _notes.GetUnreadCountAsync(NoteScope());
        return View();
    }

    // GET /Dashboard/Notifications  - feeds the bell / notification tray in the layout
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Notifications(int take = 20)
    {
        var items  = await _notes.GetRecentAsync(take, NoteScope());
        var unread = await _notes.GetUnreadCountAsync(NoteScope());
        return Json(new
        {
            unread,
            items = items.Select(n => new
            {
                id        = n.NotificationId,
                severity  = n.Severity,
                title     = n.Title,
                message   = n.Message,
                source    = n.Source,
                link      = n.Link,
                isRead    = n.IsRead,
                createdAt = DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc).ToString("o")
            })
        });
    }

    // POST /Dashboard/MarkNotificationsRead   (id omitted = mark all)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkNotificationsRead(int? id)
    {
        if (id.HasValue) await _notes.MarkReadAsync(id.Value);
        else             await _notes.MarkAllReadAsync(NoteScope());
        return Json(new { success = true });
    }

    // POST /Dashboard/PostComment
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PostComment(int id, string? body)
    {
        body = (body ?? string.Empty).Trim();
        if (body.Length > 0 && body.Length <= 2000)
            await _dashboardSvc.AddCommentAsync(id, User.Identity?.Name ?? "User", GetUserRole(), body);
        return Redirect(Url.Action(nameof(Activity), new { id }) + "#comments");
    }

    // POST /Dashboard/DeleteComment
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteComment(int id, int commentId)
    {
        await _dashboardSvc.DeleteCommentAsync(commentId, User.Identity?.Name ?? string.Empty);
        return Redirect(Url.Action(nameof(Activity), new { id }) + "#comments");
    }

    // GET /Dashboard/ActivityReport/12?rule=REQ-001   (rule omitted = every rule)
    [HttpGet]
    public async Task<IActionResult> ActivityReport(int id, string? rule, string? severity = null)
    {
        var data = await _dashboardSvc.GetActivityDetailAsync(id);
        if (data == null) return NotFound();
        var rows = await _dashboardSvc.GetIssueRowsAsync(id, rule);
        if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) rows = rows.Where(r => r.Severity != "Warning").ToList();
        else if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) rows = rows.Where(r => r.Severity == "Warning").ToList();

        static string Q(string? v)
        {
            v ??= string.Empty;
            if (v.Length > 0 && "=+-@".Contains(v[0])) v = "'" + v;       // avoid spreadsheet formula injection
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Row No,Employee,Rule,Severity,Field,Message");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", r.Row, Q(r.Employee), Q(r.RuleCode),
                                      r.Severity == "Warning" ? "Warning" : "Critical", Q(r.Field), Q(r.Message)));

        var name = string.IsNullOrWhiteSpace(rule)
            ? (string.IsNullOrWhiteSpace(severity) ? $"{data.ActivityId}_issues.csv" : $"{data.ActivityId}_{severity.ToLowerInvariant()}_report.csv")
            : $"{data.ActivityId}_{rule}.csv";
        var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv", name);
    }

    // ── Mapping: DashboardData → DashboardViewModel ───────────────────────────
    private static DashboardViewModel MapToViewModel(DashboardData data)
    {
        // Recent runs → FileRunSummary
        var recentRuns = data.RecentRuns.Select(r => new FileRunSummary
        {
            Id          = r.FileRunId,
            FileName    = r.OriginalFileName.Length > 0 ? r.OriginalFileName : r.FileName,
            ClientName  = r.ClientName,
            RecordCount = r.RecordCount,
            ErrorCount  = r.ErrorCount,
            Status      = MapStatus(r.Status),
            ProcessedAt = r.ProcessedAt ?? r.UploadedAt,
        }).ToList();

        // Recent runs → activity timeline (last 5 distinct events)
        var activity = data.RecentRuns.Take(5).Select(r =>
        {
            string type, desc;
            switch (r.Status)
            {
                case FileRunStatus.PendingApproval:
                    type = "warn";
                    desc = $"{r.OriginalFileName} flagged — {r.ErrorCount} error(s), awaiting review";
                    break;
                case FileRunStatus.Approved:
                case FileRunStatus.Delivered:
                    type = "success";
                    desc = $"{r.OriginalFileName} approved and delivered";
                    break;
                case FileRunStatus.Rejected:
                    type = "danger";
                    desc = $"{r.OriginalFileName} rejected — re-upload needed";
                    break;
                case FileRunStatus.Failed:
                    type = "danger";
                    desc = $"{r.OriginalFileName} failed during processing";
                    break;
                default:
                    type = r.ErrorCount > 0 ? "warn" : "success";
                    desc = r.ErrorCount > 0
                        ? $"{r.OriginalFileName} processed — {r.ErrorCount} error(s)"
                        : $"{r.OriginalFileName} processed successfully — {r.RecordCount:N0} records";
                    break;
            }

            var ts       = r.ProcessedAt ?? r.UploadedAt;
            var timeLabel = ts.Date == DateTime.UtcNow.Date
                ? $"Today · {ts:hh:mm tt}"
                : ts.Date == DateTime.UtcNow.Date.AddDays(-1)
                    ? $"Yesterday · {ts:h:mm tt}"
                    : ts.ToString("MMM dd · h:mm tt");

            return new ActivityItem { Type = type, Description = desc, TimeLabel = timeLabel };
        }).ToList();

        // Client stats → ClientSummary
        var clientSummaries = data.ClientStats.Select(cs =>
        {
            double successRate = cs.RunsThisWeek > 0
                ? Math.Round((double)cs.SuccessRunsThisWeek / cs.RunsThisWeek * 100, 0)
                : 100.0;

            return new ClientSummary
            {
                ClientId     = cs.ClientId,
                ClientName   = cs.ClientName,
                Status       = cs.HasPendingOrErrors ? "ReviewNeeded" : "Active",
                SuccessRate  = successRate,
                RunsThisWeek = cs.RunsThisWeek,
            };
        }).ToList();

        return new DashboardViewModel
        {
            FilesThisWeek    = data.FilesThisWeek,
            RecordsProcessed = data.RecordsProcessed,
            PendingApprovals = data.PendingApprovals,
            ErrorsThisWeek   = data.ErrorsThisWeek,
            ActiveClients    = data.ActiveClients,
            FilesLastWeek    = data.FilesLastWeek,
            RecordsLastWeek  = data.RecordsLastWeek,
            ErrorsLastWeek   = data.ErrorsLastWeek,
            LastRunAt        = data.LastRunAt,
            RecentRuns       = recentRuns,
            RecentActivity   = activity,
            ClientSummaries  = clientSummaries,
        };
    }

    // ── Map DB status → display status used by the view ──────────────────────
    private static string MapStatus(string dbStatus) => dbStatus switch
    {
        FileRunStatus.Approved  or
        FileRunStatus.Delivered => "Complete",
        FileRunStatus.PendingApproval => "PendingApproval",
        FileRunStatus.Rejected        => "Rejected",
        FileRunStatus.Failed          => "Failed",
        _                             => dbStatus,
    };

    private string GetUserRole() =>
        User.Claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.Role)?.Value
        ?? "Viewer";
}
