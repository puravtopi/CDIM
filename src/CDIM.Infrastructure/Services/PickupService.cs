using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Data;
using ClosedXML.Excel;
using Dapper;
using Microsoft.Extensions.Logging;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace CDIM.Infrastructure.Services;

/// <summary>
/// SFTP pickup: for one package, takes every file waiting in the pickup folder and
///   1. copies it to the archive folder,
///   2. processes it exactly like a manual upload (column check, rules, mapping, output file),
///   3. submits the run for approval,
///   4. removes the original from the pickup folder,
/// and reports every file and every run to the notification tray.
/// </summary>
public class PickupService : IPickupService
{
    private const string Actor = "SFTP Pickup";
    private const long   MaxBytes = 50L * 1024 * 1024;
    private static readonly TimeSpan SftpTimeout = TimeSpan.FromSeconds(30);
    private static readonly ConcurrentDictionary<int, bool> Running = new();

    private readonly IClientPackageService _pkgSvc;
    private readonly IClientService        _clientSvc;
    private readonly ISftpTestService      _sftp;
    private readonly ICensusProcessingService _proc;
    private readonly IFileRunService       _runs;
    private readonly ISourceFieldService   _fields;
    private readonly INotificationService  _notes;
    private readonly IDbConnectionFactory  _db;
    private readonly IAutoApprovalService  _auto;
    private readonly IPackageHistoryService _history;
    private readonly ILogger<PickupService> _logger;

    public PickupService(
        IClientPackageService pkgSvc, IClientService clientSvc, ISftpTestService sftp,
        ICensusProcessingService proc, IFileRunService runs, ISourceFieldService fields,
        INotificationService notes, IDbConnectionFactory db, IAutoApprovalService auto, IPackageHistoryService history, ILogger<PickupService> logger)
    {
        _auto = auto; _history = history;
        _pkgSvc = pkgSvc; _clientSvc = clientSvc; _sftp = sftp; _proc = proc; _runs = runs;
        _fields = fields; _notes = notes; _db = db; _logger = logger;
    }

    /// <summary>When the scheduler last checked the packages (UTC) - shown on the Pickup Schedule card.</summary>
    public static DateTime? LastCheckUtc { get; private set; }
    private static bool _schemaReady;
    private static readonly ConcurrentDictionary<int, string> Decisions = new();   // why the scheduler did / did not run a package (shown on the card)

    private sealed class LastRunRow
    {
        public DateTime StartedAt  { get; set; }
        public string   TriggerType { get; set; } = string.Empty;
        public string?  Message    { get; set; }
    }

    private sealed class PickupFileException : Exception
    {
        public PickupFileException(string message) : base(message) { }
    }

    // ── schedule ─────────────────────────────────────────────────────────────
    public async Task RunDueAsync(CancellationToken ct = default)
    {
        LastCheckUtc = DateTime.UtcNow;
        await EnsureSchemaAsync();
        var rows = (await _pkgSvc.GetAllPackagesAsync()).Where(r => r.IsActive).ToList();
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var pkg = await _pkgSvc.GetPackageAsync(row.ClientPackageId);
                if (pkg == null || !pkg.IsActive) continue;
                if (!TryGetDue(pkg, out var scheduleDate)) continue;

                var client = await _clientSvc.GetClientAsync(pkg.ClientId);
                if (client != null && !client.IsActive) continue;

                // already done for this day AND this scheduled time (changing the time later today runs it again)
                if (await RanForDateAsync(pkg.ClientPackageId, scheduleDate, pkg.PickupTime!.Value))
                { Decisions[pkg.ClientPackageId] = $"today's {pkg.PickupTime.Value:hh\\:mm} pickup already ran"; continue; }
                Decisions[pkg.ClientPackageId] = "running now";
                _logger.LogInformation("Pickup schedule due for package {Id} ({Name}) - running", pkg.ClientPackageId, pkg.PackageName);
                await RunPackageCoreAsync(pkg.ClientPackageId, "Schedule", scheduleDate, pkg.PickupTime, ct);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Pickup schedule check failed for package {Id} (script 015 run?)", row.ClientPackageId);
            }
        }
    }

    /// <summary>Due = today (in the package time zone) is a pickup day and the pickup time has been reached.</summary>
    private bool TryGetDue(ClientPackage pkg, out DateTime scheduleDate)
    {
        scheduleDate = default;
        if (!pkg.PickupTime.HasValue) { Decisions[pkg.ClientPackageId] = "no pickup time is saved"; return false; }
        if (string.IsNullOrWhiteSpace(pkg.SftpHost) || string.IsNullOrWhiteSpace(pkg.SftpPickupFolder)) { Decisions[pkg.ClientPackageId] = "SFTP host or pickup folder is not saved"; return false; }

        var days = (pkg.PickupDays ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (days.Count == 0) { Decisions[pkg.ClientPackageId] = "no pickup days are saved"; return false; }

        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(pkg.PickupTimeZone) ? "UTC" : pkg.PickupTimeZone); }
        catch (Exception)
        {
            _logger.LogWarning("Time zone '{Zone}' of package {Id} was not found on this server - using UTC", pkg.PickupTimeZone, pkg.ClientPackageId);
            tz = TimeZoneInfo.Utc;
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        if (!days.Contains(local.ToString("ddd", CultureInfo.InvariantCulture))) { Decisions[pkg.ClientPackageId] = $"today ({local:ddd}) is not a pickup day"; return false; }
        if (local.TimeOfDay < pkg.PickupTime.Value) { Decisions[pkg.ClientPackageId] = $"waiting for {pkg.PickupTime.Value:hh\\:mm} (now {local:HH:mm})"; return false; }

        scheduleDate = local.Date;
        return true;
    }

    private async Task<bool> RanForDateAsync(int clientPackageId, DateTime scheduleDate, TimeSpan scheduledTime)
    {
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM PackagePickupRun WHERE ClientPackageId = @clientPackageId AND ScheduleDate = @d AND ScheduledTime = @t",
            new { clientPackageId, d = scheduleDate.Date, t = new TimeSpan(scheduledTime.Hours, scheduledTime.Minutes, 0) }) > 0;
    }

    /// <summary>Creates the pickup tables / column when script 015 has not been run (safe to repeat).</summary>
    private async Task EnsureSchemaAsync()
    {
        if (_schemaReady) return;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS Notifications (
            NotificationId INT NOT NULL AUTO_INCREMENT, ClientPackageId INT NULL, FileRunId INT NULL,
            Severity VARCHAR(10) NOT NULL DEFAULT 'info', Title VARCHAR(200) NOT NULL, Message VARCHAR(2000) NULL,
            Source VARCHAR(200) NULL, Link VARCHAR(300) NULL, CreatedAt DATETIME NOT NULL, IsRead TINYINT(1) NOT NULL DEFAULT 0,
            PRIMARY KEY (NotificationId), KEY IX_Notifications_Created (CreatedAt)) ENGINE=InnoDB");
        await conn.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS PackagePickupRun (
            RunId INT NOT NULL AUTO_INCREMENT, ClientPackageId INT NOT NULL, TriggerType VARCHAR(20) NOT NULL,
            ScheduleDate DATE NULL, ScheduledTime TIME NULL, StartedAt DATETIME NOT NULL, FinishedAt DATETIME NULL,
            FilesFound INT NOT NULL DEFAULT 0, FilesProcessed INT NOT NULL DEFAULT 0, FilesFailed INT NOT NULL DEFAULT 0,
            Message VARCHAR(1000) NULL, PRIMARY KEY (RunId), KEY IX_PickupRun_Package (ClientPackageId, ScheduleDate)) ENGINE=InnoDB");
        await conn.ExecuteAsync(@"CREATE TABLE IF NOT EXISTS PackagePickupFile (
            PickupFileId INT NOT NULL AUTO_INCREMENT, ClientPackageId INT NOT NULL, FileName VARCHAR(300) NOT NULL,
            FileSize BIGINT NOT NULL, FileModified DATETIME NOT NULL, Status VARCHAR(20) NOT NULL, FileRunId INT NULL,
            ProcessedAt DATETIME NOT NULL, Message VARCHAR(2000) NULL, PRIMARY KEY (PickupFileId),
            KEY IX_PickupFile_Key (ClientPackageId, FileName(150), FileSize, FileModified)) ENGINE=InnoDB");

        var hasTime = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PackagePickupRun' AND COLUMN_NAME = 'ScheduledTime'");
        if (hasTime == 0)
            await conn.ExecuteAsync("ALTER TABLE PackagePickupRun ADD COLUMN ScheduledTime TIME NULL AFTER ScheduleDate");
        _schemaReady = true;
    }

    // ── status for the Pickup Schedule card ──────────────────────────────────
    public async Task<PickupStatus> GetStatusAsync(int clientPackageId)
    {
        var st = new PickupStatus
        {
            NextRun = "Not scheduled - choose the days and time, then Save Changes.",
            LastRun = "No pickup has run yet.",
            Heartbeat = LastCheckUtc.HasValue
                ? $"running - last checked {Math.Max(0, (int)(DateTime.UtcNow - LastCheckUtc.Value).TotalSeconds)} s ago"
                : "not started yet (it starts about 20 seconds after the application starts)"
        };
        try
        {
            await EnsureSchemaAsync();
            var pkg = await _pkgSvc.GetPackageAsync(clientPackageId);
            if (Decisions.TryGetValue(clientPackageId, out var why)) st.Heartbeat += " · this package: " + why;

            using (var conn = await _db.CreateAsync())
            {
                var recent = await conn.QueryAsync<LastRunRow>(
                    "SELECT StartedAt, TriggerType, Message FROM PackagePickupRun WHERE ClientPackageId = @clientPackageId ORDER BY StartedAt DESC LIMIT 6",
                    new { clientPackageId });
                st.Recent = recent.Select(r => $"{DateTime.SpecifyKind(r.StartedAt, DateTimeKind.Utc).ToString("MMM d, HH:mm:ss", CultureInfo.InvariantCulture)} UTC · {r.TriggerType} · {(string.IsNullOrWhiteSpace(r.Message) ? "no result recorded (still running or stopped)" : r.Message)}").ToList();
                var last = await conn.QueryFirstOrDefaultAsync<LastRunRow>(
                    "SELECT StartedAt, TriggerType, Message FROM PackagePickupRun WHERE ClientPackageId = @clientPackageId ORDER BY StartedAt DESC LIMIT 1",
                    new { clientPackageId });
                if (last != null)
                    st.LastRun = $"{DateTime.SpecifyKind(last.StartedAt, DateTimeKind.Utc).ToString("MMM d, HH:mm", CultureInfo.InvariantCulture)} UTC ({last.TriggerType}) - {(string.IsNullOrWhiteSpace(last.Message) ? "running or no result recorded" : last.Message)}";
            }

            if (pkg == null || !pkg.PickupTime.HasValue) return st;
            var days = (pkg.PickupDays ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (days.Count == 0) return st;

            TimeZoneInfo tz;
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(pkg.PickupTimeZone) ? "UTC" : pkg.PickupTimeZone); }
            catch (Exception) { tz = TimeZoneInfo.Utc; }
            var zone  = string.IsNullOrWhiteSpace(pkg.PickupTimeZone) ? "UTC" : pkg.PickupTimeZone;
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);

            if (days.Contains(local.ToString("ddd", CultureInfo.InvariantCulture)) && local.TimeOfDay >= pkg.PickupTime.Value
                && !await RanForDateAsync(clientPackageId, local.Date, pkg.PickupTime.Value))
            {
                st.NextRun = "due now - the scheduler picks it up within a minute";
                return st;
            }
            for (int d = 0; d <= 7; d++)
            {
                var date = local.Date.AddDays(d);
                if (!days.Contains(date.ToString("ddd", CultureInfo.InvariantCulture))) continue;
                var cand = date + pkg.PickupTime.Value;
                if (cand <= local) continue;
                st.NextRun = $"{cand.ToString("ddd MMM d, HH:mm", CultureInfo.InvariantCulture)} ({zone})";
                break;
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Pickup status could not be read for package {Id}", clientPackageId); }
        return st;
    }

    // ── one package ──────────────────────────────────────────────────────────
    public Task<PickupRunResult> RunPackageAsync(int clientPackageId, string trigger = "Manual",
                                                 DateTime? scheduleDate = null, CancellationToken ct = default) =>
        RunPackageCoreAsync(clientPackageId, trigger, scheduleDate, null, ct);

    private async Task<PickupRunResult> RunPackageCoreAsync(int clientPackageId, string trigger, DateTime? scheduleDate,
                                                            TimeSpan? scheduledTime, CancellationToken ct)
    {
        var result = new PickupRunResult();
        if (!Running.TryAdd(clientPackageId, true))
        {
            result.Message = "A pickup is already running for this package.";
            return result;
        }

        int runId = 0;
        string source = $"Package {clientPackageId}";
        try
        {
            var pkg = await _pkgSvc.GetPackageAsync(clientPackageId);
            if (pkg == null) { result.Message = "Package not found."; return result; }
            source = $"{pkg.ClientName} — {pkg.PackageName}";

            await EnsureSchemaAsync();
            using (var conn = await _db.CreateAsync())
            {
                runId = await conn.ExecuteScalarAsync<int>("""
                    INSERT INTO PackagePickupRun (ClientPackageId, TriggerType, ScheduleDate, ScheduledTime, StartedAt)
                    VALUES (@clientPackageId, @trigger, @d, @t, @at);
                    SELECT LAST_INSERT_ID();
                    """,
                    new { clientPackageId, trigger, d = scheduleDate?.Date,
                          t = scheduledTime.HasValue ? new TimeSpan(scheduledTime.Value.Hours, scheduledTime.Value.Minutes, 0) : (TimeSpan?)null,
                          at = DateTime.UtcNow });
            }

            await RunCoreAsync(pkg, source, trigger, result, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Pickup failed for package {Id}", clientPackageId);
            result.Success = false;
            result.Message = "Pickup failed: " + ex.Message;
            await _notes.AddAsync("error", "Pickup failed", ex.Message, clientPackageId, null, source, PackageLink(clientPackageId));
            await _history.LogAsync(clientPackageId, Actor + " (" + trigger.ToLowerInvariant() + ")", "Pickup failed", ex.Message);
        }
        finally
        {
            try
            {
                if (runId > 0)
                {
                    using var conn = await _db.CreateAsync();
                    await conn.ExecuteAsync("""
                        UPDATE PackagePickupRun
                           SET FinishedAt = @at, FilesFound = @f, FilesProcessed = @p, FilesFailed = @x, Message = @m
                         WHERE RunId = @runId
                        """,
                        new { at = DateTime.UtcNow, f = result.FilesFound, p = result.Processed, x = result.Failed,
                              m = result.Message.Length > 1000 ? result.Message[..1000] : result.Message, runId });
                }
            }
            catch { /* ignore */ }
            Running.TryRemove(clientPackageId, out _);
        }
        return result;
    }

    private static string PackageLink(int id) => $"/PackageConfig/Client?clientPackageId={id}";
    private static string Norm(string? folder)
    {
        var f = (folder ?? string.Empty).Trim().Replace('\\', '/');
        if (f.Length > 1) f = f.TrimEnd('/');
        return f.Length == 0 ? "/" : (f.StartsWith('/') ? f : "/" + f);
    }

    private static bool MatchesPattern(string name, string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        // {MMddyyyy}-style date tokens match a date written in that format (any date), so UE-{MMddyyyy}.xlsx finds UE-12222026.xlsx
        var sb = new System.Text.StringBuilder("^");
        var pat = pattern.Trim();
        int i = 0;
        while (i < pat.Length)
        {
            char c = pat[i];
            if (c == '{')
            {
                int end = pat.IndexOf('}', i + 1);
                if (end > i + 1)
                {
                    foreach (var ch in pat.Substring(i + 1, end - i - 1))
                    {
                        if (char.IsLetter(ch)) sb.Append(ch == 'M' || ch == 'd' || ch == 'y' || ch == 'H' || ch == 'h' || ch == 'm' || ch == 's' ? "\\d" : Regex.Escape(ch.ToString()));
                        else sb.Append(Regex.Escape(ch.ToString()));
                    }
                    i = end + 1;
                    continue;
                }
            }
            sb.Append(c == '*' ? ".*" : c == '?' ? "." : Regex.Escape(c.ToString()));
            i++;
        }
        sb.Append('$');
        return Regex.IsMatch(name, sb.ToString(), RegexOptions.IgnoreCase);
    }

    private async Task RunCoreAsync(ClientPackage pkg, string source, string trigger, PickupRunResult result, CancellationToken ct)
    {
        int id = pkg.ClientPackageId;
        async Task Stop(string message)
        {
            result.Success = false;
            result.Message = message;
            await _notes.AddAsync("error", "Pickup could not run", message, id, null, source, PackageLink(id));
            await _history.LogAsync(id, Actor + " (" + trigger.ToLowerInvariant() + ")", "Pickup could not run", message);
        }

        // ── connection details ──
        if (!string.IsNullOrEmpty(pkg.SftpAuthType) && !string.Equals(pkg.SftpAuthType, "Password", StringComparison.OrdinalIgnoreCase))
        { await Stop("Automatic pickup supports password login only (SSH keys are not stored yet)."); return; }

        var password = await _sftp.GetPasswordAsync(id);
        if (string.IsNullOrEmpty(password))
        { await Stop("No SFTP password is saved for this package. Type it in Package Settings and press Save Changes."); return; }

        var pickup  = Norm(pkg.SftpPickupFolder);
        var archive = string.IsNullOrWhiteSpace(pkg.SftpArchiveFolder) ? null : Norm(pkg.SftpArchiveFolder);
        if (archive == null) { await Stop("The Archive Folder is not set in Package Settings."); return; }

        var host = pkg.SftpHost.Trim();
        var port = pkg.SftpPort is > 0 and <= 65535 ? pkg.SftpPort : 22;
        var info = new ConnectionInfo(host, port, pkg.SftpUsername.Trim(), new PasswordAuthenticationMethod(pkg.SftpUsername.Trim(), password)) { Timeout = SftpTimeout };
        using var client = new SftpClient(info) { OperationTimeout = SftpTimeout };
        client.HostKeyReceived += (_, e) => e.CanTrust = true;

        try { client.Connect(); }
        catch (SshAuthenticationException) { await Stop($"Login refused by {host} for {pkg.SftpUsername}. Check the saved password."); return; }
        catch (Exception ex) { await Stop($"Could not connect to {host}:{port}. {ex.Message}"); return; }

        // ── folders ──
        if (!client.Exists(pickup) || !client.GetAttributes(pickup).IsDirectory) { await Stop($"Pickup folder {pickup} was not found on the server."); return; }
        if (!client.Exists(archive) || !client.GetAttributes(archive).IsDirectory) { await Stop($"Archive folder {archive} was not found on the server."); return; }

        var inFolder = client.ListDirectory(pickup)
            .Where(f => !f.IsDirectory && !f.Name.StartsWith('.') && !f.Name.StartsWith("~$"))
            .ToList();
        var files = inFolder
            .Where(f => MatchesPattern(f.Name, pkg.FileNamePattern))
            .OrderBy(f => f.LastWriteTimeUtc).ToList();
        result.FilesFound = files.Count;

        if (files.Count == 0)
        {
            result.Success = true;
            // Files exist but none match the File Name Pattern: say so, with the names found
            var pat = pkg.FileNamePattern?.Trim() ?? "";
            string detail = $"Nothing to pick up in {pickup}.";
            if (inFolder.Count > 0)
            {
                var names = string.Join(", ", inFolder.Take(5).Select(f => f.Name)) + (inFolder.Count > 5 ? $" and {inFolder.Count - 5} more" : "");
                detail = $"{inFolder.Count} file(s) found in {pickup} ({names}) but none match the File Name Pattern \"{pat}\". Use * as a wildcard, for example Census*.xlsx, or leave the pattern empty to pick up every file.";
                result.Message = detail;
            }
            else
                result.Message = "No files waiting in the pickup folder.";
            await _notes.AddAsync("info", "Pickup ran: no files waiting", detail, id, null, source, PackageLink(id));
            await _history.LogAsync(id, Actor + " (" + trigger.ToLowerInvariant() + ")", "Pickup ran: no files waiting", detail);
            try { client.Disconnect(); } catch { /* ignore */ }
            return;
        }

        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessFileAsync(client, pkg, source, pickup, archive, f, result, string.Equals(trigger, "Manual", StringComparison.OrdinalIgnoreCase), ct);
        }
        try { client.Disconnect(); } catch { /* ignore */ }

        result.Success = result.Failed == 0;
        result.Message = $"{result.FilesFound} file(s) found: {result.Processed} processed, {result.Failed} failed, {result.Skipped} skipped.";
        if (result.FilesFound > 1)
            await _notes.AddAsync(result.Failed > 0 ? "warning" : "success", "Pickup finished", result.Message, id, null, source, PackageLink(id));
    }

    // ── one file ─────────────────────────────────────────────────────────────
    private async Task ProcessFileAsync(SftpClient client, ClientPackage pkg, string source, string pickup, string archive,
                                        Renci.SshNet.Sftp.ISftpFile f, PickupRunResult result, bool manual, CancellationToken ct)
    {
        int pkgId = pkg.ClientPackageId;
        var name  = f.Name;
        var path  = pickup + "/" + name;
        var mod   = new DateTime(f.LastWriteTimeUtc.Ticks - f.LastWriteTimeUtc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var steps = new List<string>();

        using (var conn = await _db.CreateAsync())
        {
            // A file that is still sitting in the pickup folder is picked up again when the earlier attempt FAILED
            // (the cause may be fixed now). Only files already processed successfully are skipped on the schedule;
            // "Run pickup now" always processes whatever is waiting.
            var seen = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM PackagePickupFile WHERE ClientPackageId=@pkgId AND FileName=@name AND FileSize=@size AND FileModified=@mod AND Status IN ('Processed','NotSubmitted') AND Message LIKE '%Could not remove it from the pickup folder%'",
                new { pkgId, name, size = f.Length, mod });
            if (seen > 0 && !manual)
            {
                // the same file was already processed but could not be deleted from the pickup folder - do not process it twice
                result.Skipped++;
                return;
            }
        }
        if (DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromSeconds(10))      // still being uploaded
        {
            result.Skipped++;
            if (manual)
                await _notes.AddAsync("info", $"{name} skipped", "The file was changed less than 10 seconds ago and may still be uploading. Run the pickup again in a moment.", pkgId, null, source, PackageLink(pkgId));
            return;
        }

        int? fileRunId = null;
        string status;
        string severity;
        bool autoApproved = false;   // approved by the system: the Output Folder delivery posts its own notification
        try
        {
            if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new PickupFileException("Only .xlsx files can be processed automatically.");
            if (f.Length > MaxBytes)
                throw new PickupFileException("The file is larger than 50 MB.");

            // ── 1. copy to the archive folder ──
            byte[] bytes;
            using (var ms = new MemoryStream()) { client.DownloadFile(path, ms); bytes = ms.ToArray(); }

            // every pickup writes a NEW archive file (name + timestamp), whether or not the same name is already there
            var stamp       = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            var archiveName = Path.GetFileNameWithoutExtension(name) + "_" + stamp + Path.GetExtension(name);
            var archivePath = archive + "/" + archiveName;
            for (int n = 2; client.Exists(archivePath); n++)   // two pickups in the same second
            {
                archiveName = Path.GetFileNameWithoutExtension(name) + "_" + stamp + "_" + n + Path.GetExtension(name);
                archivePath = archive + "/" + archiveName;
            }
            using (var up = new MemoryStream(bytes)) client.UploadFile(up, archivePath, false);
            if (client.GetAttributes(archivePath).Size != bytes.Length)
                throw new PickupFileException("The archive copy does not match the original (size differs). The original was left in the pickup folder.");
            steps.Add($"Copied to archive {archivePath}");

            // ── 2. same column check as the manual upload ──
            var sourceFields = (await _fields.GetFieldsAsync(pkgId)).ToList();
            if (sourceFields.Count > 0)
            {
                List<string> headers;
                using (var hs = new MemoryStream(bytes))
                using (var wb = new XLWorkbook(hs))
                    headers = wb.Worksheets.First().Row(1).CellsUsed().Select(c => c.GetString().Trim()).Where(s => s.Length > 0).ToList();

                var expected = sourceFields.Select(x => x.FieldName.Trim().ToLowerInvariant()).ToHashSet();
                var low      = headers.Select(h => h.ToLowerInvariant()).ToList();
                var missing  = sourceFields.Select(x => x.FieldName.Trim()).Where(n => !low.Contains(n.ToLowerInvariant())).ToList();
                var extra    = headers.Where(h => !expected.Contains(h.ToLowerInvariant())).ToList();
                if (missing.Count > 0 || extra.Count > 0)
                {
                    var parts = new List<string>();
                    if (missing.Count > 0) parts.Add("Missing columns: " + string.Join(", ", missing));
                    if (extra.Count > 0)   parts.Add("Unexpected columns: " + string.Join(", ", extra));
                    throw new PickupFileException("Column mismatch - " + string.Join(". ", parts) + ". The file stays in the pickup folder.");
                }
                steps.Add("Columns match the source columns");
            }

            // ── 3. process (rules, mapping, output file) ──
            ProcessingResult pr;
            using (var ps = new MemoryStream(bytes))
                pr = await _proc.ProcessAsync(ps, name, pkgId, ct);
            steps.Add($"Processed {pr.TotalRecords} records: {pr.ValidRecords} valid, {pr.ErrorCount} errors, {pr.WarningCount} warnings");

            string? outputPath = null;
            if (pr.ScrubbedFileBytes.Length > 0 && !string.IsNullOrEmpty(pr.ScrubbedFileName))
            {
                var dir = Path.Combine(Path.GetTempPath(), "CDIM", "output", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                outputPath = Path.Combine(dir, pr.ScrubbedFileName);
                await File.WriteAllBytesAsync(outputPath, pr.ScrubbedFileBytes, ct);
                steps.Add($"Scrubbed file {pr.ScrubbedFileName} created");
            }

            int runId = await _runs.SaveProcessingResultAsync(pkg.ClientId, name, pr, Actor, outputPath, pkgId);
            fileRunId = runId;

            // ── 4. send for approval (same rule as the manual Review & Submit step) ──
            bool canSubmit = pr.ErrorCount == 0 || pr.ValidRecords > 0;
            if (canSubmit)
            {
                await _runs.SubmitForApprovalAsync(runId);
                steps.Add($"Submitted for approval (run #{runId})");
                status   = "Processed";
                severity = pr.ErrorCount > 0 || pr.WarningCount > 0 ? "warning" : "success";

                // no errors and no warnings: approve directly and save the scrubbed file to the Output Folder
                var auto = await _auto.TryAutoApproveAsync(runId, pr.TotalRecords, pr.ErrorCount, pr.WarningCount);
                if (auto.Approved)
                {
                    autoApproved = true;
                    steps.Add(auto.Message);
                    if (!auto.Delivered) severity = "warning";
                }
            }
            else
            {
                steps.Add($"Not submitted: no valid rows (run #{runId})");
                status   = "NotSubmitted";
                severity = "error";
            }

            // ── 5. archive copy is safe and the file is processed: clear the pickup folder ──
            try { client.DeleteFile(path); steps.Add("Removed from the pickup folder"); }
            catch (Exception ex) { steps.Add("Could not remove it from the pickup folder: " + ex.Message); }

            result.Processed++;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Pickup of {File} failed for package {Id}", name, pkgId);
            steps.Add("Failed: " + (ex is PickupFileException ? ex.Message : ex.GetType().Name + " - " + ex.Message));
            status   = "Failed";
            severity = "error";
            result.Failed++;
        }

        var message = string.Join(" · ", steps);
        using (var conn = await _db.CreateAsync())
        {
            await conn.ExecuteAsync("""
                INSERT INTO PackagePickupFile (ClientPackageId, FileName, FileSize, FileModified, Status, FileRunId, ProcessedAt, Message)
                VALUES (@pkgId, @name, @size, @mod, @status, @fileRunId, @at, @message)
                """,
                new { pkgId, name, size = f.Length, mod, status, fileRunId, at = DateTime.UtcNow,
                      message = message.Length > 2000 ? message[..2000] : message });
        }

        await _history.LogAsync(pkgId, Actor + (manual ? " (manual)" : " (scheduled)"),
            status switch
            {
                "Processed"    => autoApproved ? $"File picked up and auto-approved: {name}" : $"File picked up and sent for approval: {name}",
                "NotSubmitted" => $"File processed, nothing to approve: {name}",
                _              => $"File pickup failed: {name}"
            }, message);

        var title = status switch
        {
            "Processed"    => $"{name} picked up and sent for approval",
            "NotSubmitted" => $"{name} processed, nothing to approve",
            _              => $"{name} could not be processed"
        };
        if (!autoApproved)   // no "sent for approval" notification for a file that was approved directly
            await _notes.AddAsync(severity, title, message, pkgId, fileRunId, source,
                fileRunId.HasValue && status == "Processed" ? $"/Approval/Index?review={fileRunId}" : PackageLink(pkgId));
    }
}
