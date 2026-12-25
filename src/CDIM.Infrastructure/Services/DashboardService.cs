using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Data;
using Dapper;

namespace CDIM.Infrastructure.Services;

public class DashboardService : IDashboardService
{
    private readonly IDbConnectionFactory  _db;
    private readonly IFileRunRepository    _fileRunRepo;
    private readonly IClientService        _clientSvc;

    public DashboardService(
        IDbConnectionFactory db,
        IFileRunRepository   fileRunRepo,
        IClientService       clientSvc)
    {
        _db          = db;
        _fileRunRepo = fileRunRepo;
        _clientSvc   = clientSvc;
    }

    public async Task<DashboardData> GetDashboardAsync()
    {
        // ── Week boundaries (rolling 7 days is used for "this week",
        //    the 7 days before that for "last week") ─────────────────────────
        var now          = DateTime.UtcNow;
        var weekStart    = now.AddDays(-7).Date;
        var lastWeekStart= now.AddDays(-14).Date;

        // ── Run everything in parallel ────────────────────────────────────────
        var statsTask       = GetStatsAsync(weekStart, lastWeekStart);
        var recentRunsTask  = _fileRunRepo.GetRecentAsync(6);
        var clientStatsTask = GetClientStatsAsync(weekStart);
        var activeClientsTask = _clientSvc.GetActiveClientsAsync();

        await Task.WhenAll(statsTask, recentRunsTask, clientStatsTask, activeClientsTask);

        var stats        = await statsTask;
        var recentRuns   = (await recentRunsTask).ToList();
        var clientStats  = await clientStatsTask;
        var activeClients= (await activeClientsTask).ToList();

        // ── Format last-run time ──────────────────────────────────────────────
        string? lastRunAt = null;
        var lastRun = recentRuns.FirstOrDefault();
        if (lastRun != null)
        {
            var ts = lastRun.ProcessedAt ?? lastRun.UploadedAt;
            lastRunAt = ts.Date == DateTime.UtcNow.Date
                ? $"today {ts:hh:mm tt}"
                : ts.ToString("MMM dd · hh:mm tt");
        }

        return new DashboardData
        {
            FilesThisWeek    = stats.FilesThisWeek,
            RecordsProcessed = stats.RecordsProcessed,
            PendingApprovals = stats.PendingApprovals,
            ErrorsThisWeek   = stats.ErrorsThisWeek,
            FilesLastWeek    = stats.FilesLastWeek,
            RecordsLastWeek  = stats.RecordsLastWeek,
            ErrorsLastWeek   = stats.ErrorsLastWeek,
            ActiveClients    = activeClients.Count,
            LastRunAt        = lastRunAt,
            RecentRuns       = recentRuns,
            ClientStats      = clientStats,
        };
    }

    // ── Stats SQL (single query, all aggregates) ──────────────────────────────
    private async Task<RawStats> GetStatsAsync(DateTime weekStart, DateTime lastWeekStart)
    {
        const string sql = """
            SELECT
                COUNT(CASE WHEN UploadedAt >= @WeekStart    THEN 1 END)                                     AS FilesThisWeek,
                COALESCE(SUM(CASE WHEN UploadedAt >= @WeekStart    THEN RecordCount END), 0)                 AS RecordsProcessed,
                COALESCE(SUM(CASE WHEN UploadedAt >= @WeekStart    THEN ErrorCount  END), 0)                 AS ErrorsThisWeek,
                COUNT(CASE WHEN Status = 'PendingApproval'  THEN 1 END)                                     AS PendingApprovals,
                COUNT(CASE WHEN UploadedAt >= @LastWeekStart AND UploadedAt < @WeekStart THEN 1 END)         AS FilesLastWeek,
                COALESCE(SUM(CASE WHEN UploadedAt >= @LastWeekStart AND UploadedAt < @WeekStart
                                  THEN RecordCount END), 0)                                                  AS RecordsLastWeek,
                COALESCE(SUM(CASE WHEN UploadedAt >= @LastWeekStart AND UploadedAt < @WeekStart
                                  THEN ErrorCount  END), 0)                                                  AS ErrorsLastWeek
            FROM FileRuns
            """;

        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleAsync<RawStats>(sql, new
        {
            WeekStart     = weekStart,
            LastWeekStart = lastWeekStart,
        });
    }

    // ── Per-client aggregates ─────────────────────────────────────────────────
    private async Task<List<ClientRunStats>> GetClientStatsAsync(DateTime weekStart)
    {
        const string sql = """
            SELECT
                c.ClientId,
                c.Name                                                                                AS ClientName,
                COUNT(fr.FileRunId)                                                                   AS RunsThisWeek,
                COALESCE(SUM(CASE WHEN fr.ErrorCount = 0
                                   AND fr.Status NOT IN ('Rejected','Failed')
                                   THEN 1 ELSE 0 END), 0)                                            AS SuccessRunsThisWeek,
                MAX(CASE WHEN fr.Status IN ('PendingApproval','Failed','Rejected')
                         THEN 1 ELSE 0 END)                                                          AS HasPendingOrErrors
            FROM Clients c
            LEFT JOIN FileRuns fr
                   ON fr.ClientId = c.ClientId
                  AND fr.UploadedAt >= @WeekStart
            WHERE c.IsActive = 1
            GROUP BY c.ClientId, c.Name
            ORDER BY c.Name
            """;

        using var conn = await _db.CreateAsync();
        var rows = await conn.QueryAsync<ClientRunStatsRaw>(sql, new { WeekStart = weekStart });

        return rows.Select(r => new ClientRunStats
        {
            ClientId             = r.ClientId,
            ClientName           = r.ClientName,
            RunsThisWeek         = r.RunsThisWeek,
            SuccessRunsThisWeek  = r.SuccessRunsThisWeek,
            HasPendingOrErrors   = r.HasPendingOrErrors == 1,
        }).ToList();
    }

    // ── Client activity overview (Dashboard) ──────────────────────────────────
    public async Task<ClientDashboardData> GetClientDashboardAsync(int? clientId, DateTime? from = null, DateTime? to = null)
    {
        var now      = DateTime.UtcNow;
        var since    = now.AddDays(-30);
        var sincePrv = now.AddDays(-60);
        var until    = DateTime.MaxValue;
        bool ranged  = from.HasValue || to.HasValue;
        DateTime? dFrom = null, dTo = null;
        if (ranged)
        {
            var f = (from ?? to!.Value).Date;
            var t2 = (to ?? from!.Value).Date;
            if (t2 < f) (f, t2) = (t2, f);
            dFrom = f; dTo = t2;
            since    = f;
            until    = t2.AddDays(1);
            sincePrv = since - (until - since);   // the period just before, same length
        }

        using var conn = await _db.CreateAsync();

        var clients = (await conn.QueryAsync<ClientOption>(
            "SELECT ClientId, Name FROM Clients WHERE IsActive = 1 ORDER BY Name")).ToList();

        var data = new ClientDashboardData { Clients = clients, AsOf = now, DateFrom = dFrom, DateTo = dTo };
        if (clients.Count == 0) return data;

        var selected = clients.FirstOrDefault(c => c.ClientId == clientId) ?? clients[0];
        data.ClientId   = selected.ClientId;
        data.ClientName = selected.Name;

        var runs = (await conn.QueryAsync<FileRun>(
            """
            SELECT fr.FileRunId, fr.FileName, fr.OriginalFileName, fr.RecordCount,
                   fr.ErrorCount, fr.WarningCount, fr.Status, fr.OutputFilePath,
                   fr.UploadedAt, fr.ClientPackageId, cp.PackageName
            FROM   FileRuns fr
            LEFT   JOIN ClientPackages cp ON cp.ClientPackageId = fr.ClientPackageId
            WHERE  fr.ClientId = @ClientId
              AND (fr.UploadedAt >= @SincePrev OR fr.Status = 'PendingApproval')
            ORDER  BY fr.UploadedAt DESC
            """, new { ClientId = selected.ClientId, SincePrev = sincePrv })).ToList();

        data.ActivePackages = (await conn.QueryAsync<string>(
            "SELECT PackageName FROM ClientPackages WHERE ClientId = @ClientId AND IsActive = 1 ORDER BY PackageName",
            new { ClientId = selected.ClientId })).ToList();

        static string Bucket(string st) => st switch
        {
            FileRunStatus.PendingApproval                         => "awaiting",
            FileRunStatus.Approved or FileRunStatus.Delivered     => "completed",
            FileRunStatus.Failed                                  => "failed",
            FileRunStatus.Rejected                                => "rejected",
            _                                                     => ""
        };

        var current = runs.Where(r => r.UploadedAt >= since && r.UploadedAt < until).ToList();
        data.Total     = current.Count;
        data.TotalPrev = ranged ? runs.Count(r => r.UploadedAt < since && r.UploadedAt >= sincePrv)
                                : runs.Count(r => r.UploadedAt < since);
        data.Completed = current.Count(r => Bucket(r.Status) == "completed");
        data.Failed    = current.Count(r => Bucket(r.Status) == "failed");
        data.Rejected  = current.Count(r => Bucket(r.Status) == "rejected");
        data.Awaiting  = ranged ? current.Count(r => Bucket(r.Status) == "awaiting")
                                : runs.Count(r => Bucket(r.Status) == "awaiting");

        // Rows: last 30 days plus anything still awaiting approval
        data.Rows = runs
            .Where(r => Bucket(r.Status) != "" && (ranged ? (r.UploadedAt >= since && r.UploadedAt < until)
                                                          : (r.UploadedAt >= since || Bucket(r.Status) == "awaiting")))
            .Take(500)
            .Select(r =>
            {
                int crit = Math.Clamp(r.ErrorCount, 0, Math.Max(r.RecordCount, 0));
                int warn = Math.Clamp(r.WarningCount, 0, Math.Max(r.RecordCount - crit, 0));
                return new ActivityRow
                {
                    FileRunId    = r.FileRunId,
                    ActivityId   = $"ACT-{r.UploadedAt:yyyyMMdd}-{r.FileRunId:D4}",
                    FileName     = string.IsNullOrEmpty(r.OriginalFileName) ? r.FileName : r.OriginalFileName,
                    PackageId    = r.ClientPackageId,
                    PackageName  = string.IsNullOrEmpty(r.PackageName) ? "—" : r.PackageName!,
                    ReceivedAt   = r.UploadedAt,
                    Bucket       = Bucket(r.Status),
                    Records      = r.RecordCount,
                    CriticalRows = crit,
                    WarningRows  = warn,
                    HasOutput    = !string.IsNullOrEmpty(r.OutputFilePath),
                };
            }).ToList();

        return data;
    }

    // ── Approval queue ────────────────────────────────────────────────────────
    private class RunCount { public int FileRunId { get; set; } public int N { get; set; } }

    public async Task<int> GetPendingApprovalCountAsync()
    {
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM FileRuns WHERE Status = 'PendingApproval'");
    }

    public async Task<List<ApprovalQueueItem>> GetApprovalQueueAsync()
    {
        using var conn = await _db.CreateAsync();

        var runs = (await conn.QueryAsync<FileRun>(
            """
            SELECT fr.FileRunId, fr.FileName, fr.OriginalFileName, fr.RecordCount,
                   fr.ErrorCount, fr.WarningCount, fr.UploadedAt, fr.ClientPackageId,
                   c.Name AS ClientName, cp.PackageName
            FROM   FileRuns fr
            JOIN   Clients c ON c.ClientId = fr.ClientId
            LEFT   JOIN ClientPackages cp ON cp.ClientPackageId = fr.ClientPackageId
            WHERE  fr.Status = 'PendingApproval'
            ORDER  BY fr.UploadedAt ASC, fr.FileRunId ASC
            """)).ToList();
        if (runs.Count == 0) return new List<ApprovalQueueItem>();

        var ids = runs.Select(r => r.FileRunId).ToList();

        await EnsureIssueIndexAsync(conn);
        // one pass over ValidationErrors (per row: has an error? has a warning?) instead of a correlated sub-query per row
        var need = ids.Where(i => !RowCounts.ContainsKey(i)).ToList();
        if (need.Count > 0)
        {
            var fresh = (await conn.QueryAsync<(int FileRunId, int Crit, int WarnOnly)>(
                """
                SELECT FileRunId,
                       CAST(COALESCE(SUM(HasErr), 0) AS SIGNED) AS Crit,
                       CAST(COALESCE(SUM(CASE WHEN HasErr = 0 AND HasWarn = 1 THEN 1 ELSE 0 END), 0) AS SIGNED) AS WarnOnly
                FROM  (SELECT FileRunId, RowNumber,
                              MAX(Severity = 'Error')   AS HasErr,
                              MAX(Severity = 'Warning') AS HasWarn
                       FROM   ValidationErrors
                       WHERE  FileRunId IN @need
                       GROUP  BY FileRunId, RowNumber) r
                GROUP  BY FileRunId
                """, new { need })).ToList();
            foreach (var id in need) RowCounts[id] = (0, 0);
            foreach (var x in fresh) RowCounts[x.FileRunId] = (x.Crit, x.WarnOnly);
        }
        var crit = ids.ToDictionary(i => i, i => RowCounts[i].Crit);
        var warn = ids.ToDictionary(i => i, i => RowCounts[i].WarnOnly);

        var now = DateTime.UtcNow;
        return runs.Select(r =>
        {
            crit.TryGetValue(r.FileRunId, out var c);
            warn.TryGetValue(r.FileRunId, out var w);
            if (c == 0 && w == 0)   // older runs without stored row-level errors
            {
                c = Math.Clamp(r.ErrorCount, 0, Math.Max(r.RecordCount, 0));
                w = Math.Clamp(r.WarningCount, 0, Math.Max(r.RecordCount - c, 0));
            }
            return new ApprovalQueueItem
            {
                FileRunId    = r.FileRunId,
                ActivityId   = $"ACT-{r.UploadedAt:yyyyMMdd}-{r.FileRunId:D4}",
                FileName     = string.IsNullOrEmpty(r.OriginalFileName) ? r.FileName : r.OriginalFileName,
                ClientName   = r.ClientName,
                PackageName  = string.IsNullOrEmpty(r.PackageName) ? "—" : r.PackageName!,
                Records      = r.RecordCount,
                CriticalRows = c,
                WarningRows  = w,
                ReceivedAt   = r.UploadedAt,
                WaitingHours = Math.Max(0, (int)(now - r.UploadedAt).TotalHours),
            };
        }).ToList();
    }

    // ── Activity detail (Process Summary) ──────────────────────────────────────
    private class RuleAgg
    {
        public string? Code { get; set; }
        public string  Severity { get; set; } = "Error";
        public string? Field { get; set; }
        public int     RowTotal { get; set; }
        public string? RuleName { get; set; }
        public string? Description { get; set; }
        public string? Message { get; set; }
    }

    private static readonly Dictionary<string, string> BuiltInRules = new()
    {
        ["SRC-REQ"]  = "Missing required field",
        ["SRC-LEN"]  = "Exceeds maximum length",
        ["SRC-TYPE"] = "Value does not match the column data type",
        ["SRC-FMT"]  = "Value does not match the configured format",
        ["MAP-ROW"]  = "Output column could not be produced",
        ["LKP-008"]  = "Value not found in lookup table",
    };

    // Row counts and rule totals of a processed file never change, so they are worked out once per file and kept in memory.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (int Crit, int WarnOnly)> RowCounts = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, List<RuleIssue>> RuleCache = new();

    // Covering index for the per-row / per-rule counts. Built once, in the background, so no screen waits for it.
    private static int _issueIndexState;
    private Task EnsureIssueIndexAsync(System.Data.IDbConnection conn)
    {
        if (System.Threading.Interlocked.Exchange(ref _issueIndexState, 1) != 0) return Task.CompletedTask;
        var db = _db;
        _ = Task.Run(async () =>
        {
            try
            {
                using var c = await db.CreateAsync();
                var exists = await c.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'ValidationErrors' AND index_name = 'IX_VE_Run_Row_Sev'");
                if (exists == 0)
                    await c.ExecuteAsync("CREATE INDEX IX_VE_Run_Row_Sev ON ValidationErrors (FileRunId, RowNumber, Severity, RuleCode)");
            }
            catch { /* the screens still work without the index, just slower */ }
        });
        return Task.CompletedTask;
    }

    public async Task<ActivityDetailData?> GetActivityDetailAsync(int fileRunId)
    {
        using var conn = await _db.CreateAsync();

        var run = await conn.QuerySingleOrDefaultAsync<FileRun>(
            """
            SELECT fr.FileRunId, fr.ClientId, fr.FileName, fr.OriginalFileName, fr.RecordCount,
                   fr.ErrorCount, fr.WarningCount, fr.Status, fr.OutputFilePath, fr.UploadedBy,
                   fr.UploadedAt, fr.ProcessedAt, fr.ClientPackageId,
                   c.Name AS ClientName, cp.PackageName
            FROM   FileRuns fr
            JOIN   Clients c ON c.ClientId = fr.ClientId
            LEFT   JOIN ClientPackages cp ON cp.ClientPackageId = fr.ClientPackageId
            WHERE  fr.FileRunId = @Id
            """, new { Id = fileRunId });
        if (run is null) return null;

        var data = new ActivityDetailData
        {
            FileRunId   = run.FileRunId,
            ActivityId  = $"ACT-{run.UploadedAt:yyyyMMdd}-{run.FileRunId:D4}",
            ClientName  = run.ClientName,
            PackageName = string.IsNullOrEmpty(run.PackageName) ? "—" : run.PackageName!,
            FileName    = string.IsNullOrEmpty(run.OriginalFileName) ? run.FileName : run.OriginalFileName,
            Status      = run.Status,
            UploadedBy  = run.UploadedBy,
            ReceivedAt  = run.UploadedAt,
            HasOutput   = !string.IsNullOrEmpty(run.OutputFilePath),
            TotalRows   = run.RecordCount,
        };

        await EnsureIssueIndexAsync(conn);
        if (!RowCounts.TryGetValue(fileRunId, out var rowCounts))
        {
            rowCounts = await conn.QuerySingleAsync<(int Crit, int WarnOnly)>(
                """
                SELECT CAST(COALESCE(SUM(HasErr), 0) AS SIGNED) AS Crit,
                       CAST(COALESCE(SUM(CASE WHEN HasErr = 0 AND HasWarn = 1 THEN 1 ELSE 0 END), 0) AS SIGNED) AS WarnOnly
                FROM  (SELECT MAX(Severity = 'Error') AS HasErr, MAX(Severity = 'Warning') AS HasWarn
                       FROM   ValidationErrors WHERE FileRunId = @Id GROUP BY RowNumber) r
                """, new { Id = fileRunId }, commandTimeout: 600);
            RowCounts[fileRunId] = rowCounts;
        }
        data.CriticalRows   = rowCounts.Crit;
        data.WarningOnlyRows = rowCounts.WarnOnly;

        if (RuleCache.TryGetValue(fileRunId, out var cachedRules)) data.Rules = cachedRules;
        else
        {
            var aggs = await conn.QueryAsync<RuleAgg>(
                """
                SELECT COALESCE(a.RuleCode, '—') AS Code, a.Severity, a.Field, a.RowTotal,
                       pr.RuleName, pr.Description, a.Message
                FROM  (SELECT RuleCode, Severity, MIN(FieldName) AS Field,
                              COUNT(DISTINCT RowNumber) AS RowTotal, MIN(Message) AS Message
                       FROM   ValidationErrors
                       WHERE  FileRunId = @Id
                       GROUP  BY RuleCode, Severity) a
                LEFT  JOIN (SELECT RuleKey, MIN(RuleName) AS RuleName, MIN(Description) AS Description
                            FROM   PackageValidationRules
                            WHERE  ClientPackageId = @Pkg
                            GROUP  BY RuleKey) pr
                       ON pr.RuleKey = a.RuleCode COLLATE utf8mb4_unicode_ci
                """, new { Id = fileRunId, Pkg = run.ClientPackageId ?? 0 }, commandTimeout: 600);

            data.Rules = aggs.Select(a => new RuleIssue
            {
                Code        = a.Code ?? "—",
                Severity    = a.Severity == "Warning" ? "Warning" : "Critical",
                Field       = a.Field ?? string.Empty,
                Rows        = a.RowTotal,
                Description = !string.IsNullOrWhiteSpace(a.Description) ? a.Description!
                            : !string.IsNullOrWhiteSpace(a.RuleName) ? a.RuleName!
                            : BuiltInRules.TryGetValue(a.Code ?? "", out var b) ? b
                            : a.Message ?? string.Empty,
            })
            .OrderBy(r => r.Severity == "Critical" ? 0 : 1).ThenByDescending(r => r.Rows).ToList();
            RuleCache[fileRunId] = data.Rules;
        }

        data.HeldSince = await conn.ExecuteScalarAsync<DateTime?>(
            "SELECT MIN(CreatedAt) FROM ApprovalRecords WHERE FileRunId = @Id", new { Id = fileRunId });

        var review = await conn.QueryFirstOrDefaultAsync<(string? ReviewedBy, string? RejectReason)>(
            "SELECT ReviewedBy, RejectReason FROM ApprovalRecords WHERE FileRunId = @Id AND Decision IS NOT NULL ORDER BY ApprovalId DESC LIMIT 1",
            new { Id = fileRunId });
        data.ReviewedBy   = review.ReviewedBy;
        data.RejectReason = review.RejectReason;

        data.Notify = (await conn.QueryAsync<string>(
            "SELECT FullName FROM Users WHERE IsActive = 1 AND Role = 'ProcessManager' ORDER BY FullName")).ToList();

        data.Comments = (await conn.QueryAsync<CommentItem>(
            "SELECT CommentId, UserName, UserRole, Body, CreatedAt FROM FileRunComments WHERE FileRunId = @Id ORDER BY CreatedAt, CommentId",
            new { Id = fileRunId })).ToList();

        return data;
    }

    public async Task<List<IssueRow>> GetIssueRowsAsync(int fileRunId, string? ruleCode)
    {
        using var conn = await _db.CreateAsync();
        var rows = await conn.QueryAsync<IssueRow>(
            """
            SELECT RowNumber AS `Row`, COALESCE(Detail, '') AS Employee, COALESCE(RuleCode, '') AS RuleCode,
                   Severity, COALESCE(FieldName, '') AS Field, Message
            FROM   ValidationErrors
            WHERE  FileRunId = @Id AND (@Rule IS NULL OR RuleCode = @Rule)
            ORDER  BY RowNumber, RuleCode
            """, new { Id = fileRunId, Rule = string.IsNullOrWhiteSpace(ruleCode) ? null : ruleCode });
        return rows.ToList();
    }

    public async Task AddCommentAsync(int fileRunId, string userName, string userRole, string body)
    {
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(
            "INSERT INTO FileRunComments (FileRunId, UserName, UserRole, Body, CreatedAt) VALUES (@FileRunId, @UserName, @UserRole, @Body, @Now)",
            new { FileRunId = fileRunId, UserName = userName, UserRole = userRole, Body = body, Now = DateTime.UtcNow });
    }

    public async Task<bool> DeleteCommentAsync(int commentId, string userName)
    {
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteAsync(
            "DELETE FROM FileRunComments WHERE CommentId = @Id AND UserName = @UserName",
            new { Id = commentId, UserName = userName }) > 0;
    }

    // ── Private raw-query shapes ──────────────────────────────────────────────
    private class RawStats
    {
        public int FilesThisWeek    { get; set; }
        public int RecordsProcessed { get; set; }
        public int ErrorsThisWeek   { get; set; }
        public int PendingApprovals { get; set; }
        public int FilesLastWeek    { get; set; }
        public int RecordsLastWeek  { get; set; }
        public int ErrorsLastWeek   { get; set; }
    }

    private class ClientRunStatsRaw
    {
        public int    ClientId             { get; set; }
        public string ClientName           { get; set; } = string.Empty;
        public int    RunsThisWeek         { get; set; }
        public int    SuccessRunsThisWeek  { get; set; }
        public int    HasPendingOrErrors   { get; set; }
    }
}
