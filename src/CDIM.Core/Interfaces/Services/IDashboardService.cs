using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IDashboardService
{
    /// <summary>
    /// Returns all data needed to render the dashboard in one async call.
    /// </summary>
    Task<DashboardData> GetDashboardAsync();

    /// <summary>
    /// Activity overview for one client (last 30 days): stat cards, held-for-approval
    /// banner data and the Recent Processing Activities rows. clientId null = first active client.
    /// </summary>
    Task<ClientDashboardData> GetClientDashboardAsync(int? clientId, DateTime? from = null, DateTime? to = null);

    /// <summary>Process Summary for one activity (file run). Null when not found.</summary>
    Task<ActivityDetailData?> GetActivityDetailAsync(int fileRunId);

    /// <summary>Failing rows for the Rule Report / Download Report (ruleCode null = every rule).</summary>
    Task<List<IssueRow>> GetIssueRowsAsync(int fileRunId, string? ruleCode);

    /// <summary>Every activity currently awaiting approval, oldest first.</summary>
    Task<List<ApprovalQueueItem>> GetApprovalQueueAsync();

    /// <summary>Number of activities awaiting approval (sidebar badge).</summary>
    Task<int> GetPendingApprovalCountAsync();

    Task AddCommentAsync(int fileRunId, string userName, string userRole, string body);
    Task<bool> DeleteCommentAsync(int commentId, string userName);
}

/// <summary>Aggregated stats + lists returned by IDashboardService.</summary>
public class DashboardData
{
    // ── This-week stats ───────────────────────────────────────────────────────
    public int FilesThisWeek    { get; set; }
    public int RecordsProcessed { get; set; }
    public int PendingApprovals { get; set; }
    public int ErrorsThisWeek   { get; set; }
    public int ActiveClients    { get; set; }

    // ── Last-week stats (for deltas) ─────────────────────────────────────────
    public int FilesLastWeek    { get; set; }
    public int RecordsLastWeek  { get; set; }
    public int ErrorsLastWeek   { get; set; }

    // ── Formatted last-run time ───────────────────────────────────────────────
    public string? LastRunAt    { get; set; }

    // ── Detail lists ─────────────────────────────────────────────────────────
    public List<FileRun>        RecentRuns   { get; set; } = new();
    public List<ClientRunStats> ClientStats  { get; set; } = new();
}

/// <summary>Per-client aggregation over the current week.</summary>
public class ClientRunStats
{
    public int    ClientId          { get; set; }
    public string ClientName        { get; set; } = string.Empty;
    public int    RunsThisWeek      { get; set; }
    public int    SuccessRunsThisWeek { get; set; }
    public bool   HasPendingOrErrors  { get; set; }
}

public class ClientOption
{
    public int    ClientId { get; set; }
    public string Name     { get; set; } = string.Empty;
}

/// <summary>One row of "Recent Processing Activities".</summary>
public class ActivityRow
{
    public int      FileRunId       { get; set; }
    public string   ActivityId      { get; set; } = string.Empty;
    public string   FileName        { get; set; } = string.Empty;
    public int?     PackageId       { get; set; }
    public string   PackageName     { get; set; } = string.Empty;
    public DateTime ReceivedAt      { get; set; }
    /// <summary>awaiting | completed | failed | rejected</summary>
    public string   Bucket          { get; set; } = string.Empty;
    public int      Records         { get; set; }
    public int      CriticalRows    { get; set; }
    public int      WarningRows     { get; set; }
    public bool     HasOutput       { get; set; }
}

public class ClientDashboardData
{
    public int    ClientId   { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public List<ClientOption> Clients { get; set; } = new();

    public int Total        { get; set; }
    public int TotalPrev    { get; set; }
    public int Completed    { get; set; }
    public int Awaiting     { get; set; }
    public int Failed       { get; set; }
    public int Rejected     { get; set; }

    public List<string>      ActivePackages { get; set; } = new();
    public List<ActivityRow> Rows           { get; set; } = new();
    public DateTime          AsOf           { get; set; }
    /// <summary>Date filter in use (both null = the old "last 30 days" view).</summary>
    public DateTime?         DateFrom       { get; set; }
    public DateTime?         DateTo         { get; set; }
}

public class RuleIssue
{
    public string Code        { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Field       { get; set; } = string.Empty;
    /// <summary>Critical | Warning</summary>
    public string Severity    { get; set; } = "Critical";
    public int    Rows        { get; set; }
}

public class CommentItem
{
    public int      CommentId { get; set; }
    public string   UserName  { get; set; } = string.Empty;
    public string   UserRole  { get; set; } = string.Empty;
    public string   Body      { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class IssueRow
{
    public int    Row      { get; set; }
    public string Employee { get; set; } = string.Empty;
    public string RuleCode { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string Field    { get; set; } = string.Empty;
    public string Message  { get; set; } = string.Empty;
}

public class ActivityDetailData
{
    public int      FileRunId    { get; set; }
    public string   ActivityId   { get; set; } = string.Empty;
    public string   ClientName   { get; set; } = string.Empty;
    public string   PackageName  { get; set; } = string.Empty;
    public string   FileName     { get; set; } = string.Empty;
    public string   Status       { get; set; } = string.Empty;
    public string   UploadedBy   { get; set; } = string.Empty;
    public DateTime ReceivedAt   { get; set; }
    public DateTime? HeldSince   { get; set; }
    public bool     HasOutput    { get; set; }
    public string?  ReviewedBy   { get; set; }
    public string?  RejectReason { get; set; }

    public int TotalRows       { get; set; }
    public int CriticalRows    { get; set; }
    public int WarningOnlyRows { get; set; }
    public int CleanRows => Math.Max(TotalRows - CriticalRows - WarningOnlyRows, 0);

    public List<string>    Notify   { get; set; } = new();
    public List<RuleIssue> Rules    { get; set; } = new();
    public List<CommentItem> Comments { get; set; } = new();
}

/// <summary>One row of the Approval Queue.</summary>
public class ApprovalQueueItem
{
    public int      FileRunId    { get; set; }
    public string   ActivityId   { get; set; } = string.Empty;
    public string   FileName     { get; set; } = string.Empty;
    public string   ClientName   { get; set; } = string.Empty;
    public string   PackageName  { get; set; } = string.Empty;
    public int      Records      { get; set; }
    public int      CriticalRows { get; set; }
    public int      WarningRows  { get; set; }
    public DateTime ReceivedAt   { get; set; }
    public int      WaitingHours { get; set; }
}

/// <summary>Everything the Approval Queue screen (Queue tab + Review tab) needs.</summary>
public class ApprovalQueueData
{
    public List<ApprovalQueueItem> Items { get; set; } = new();
    public string  RoleLabel   { get; set; } = "Process Manager";
    public List<string> ClientNames { get; set; } = new();
    public int?    ReviewId    { get; set; }
    public ActivityDetailData? Review { get; set; }
    /// <summary>Date filter of the queue list (both null = every pending file).</summary>
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo   { get; set; }
    /// <summary>Pending files that fall outside the chosen dates.</summary>
    public int OutsideRange { get; set; }
}
