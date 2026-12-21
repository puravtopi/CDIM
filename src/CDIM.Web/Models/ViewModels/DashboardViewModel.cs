namespace CDIM.Web.Models.ViewModels;

public class DashboardViewModel
{
    // ── Stats ──────────────────────────────────────
    public int FilesThisWeek         { get; set; }
    public int RecordsProcessed      { get; set; }
    public int PendingApprovals      { get; set; }
    public int ErrorsThisWeek        { get; set; }
    public int ActiveClients         { get; set; }

    public int FilesLastWeek         { get; set; }
    public int RecordsLastWeek       { get; set; }
    public int ErrorsLastWeek        { get; set; }

    // ── Recent file runs ──────────────────────────
    public List<FileRunSummary> RecentRuns { get; set; } = new();

    // ── Activity timeline ─────────────────────────
    public List<ActivityItem> RecentActivity { get; set; } = new();

    // ── Client health ─────────────────────────────
    public List<ClientSummary> ClientSummaries { get; set; } = new();

    public string? LastRunAt { get; set; }
}

public class FileRunSummary
{
    public int     Id          { get; set; }
    public string  FileName    { get; set; } = string.Empty;
    public string  ClientName  { get; set; } = string.Empty;
    public int     RecordCount { get; set; }
    public int     ErrorCount  { get; set; }
    public string  Status      { get; set; } = string.Empty;    // Complete | PendingApproval | Rejected
    public DateTime ProcessedAt { get; set; }
}

public class ActivityItem
{
    public string Type        { get; set; } = "info";   // success | warn | danger
    public string Description { get; set; } = string.Empty;
    public string TimeLabel   { get; set; } = string.Empty;
}

public class ClientSummary
{
    public int    ClientId    { get; set; }
    public string ClientName  { get; set; } = string.Empty;
    public string Status      { get; set; } = string.Empty;
    public double SuccessRate { get; set; }
    public int    RunsThisWeek { get; set; }
}
