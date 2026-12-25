using ClosedXML.Excel;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using CDIM.Web.Models.ViewModels;
using CDIM.Core.Models;
using CDIM.Core.Interfaces.Services;
using ClientOption = CDIM.Web.Models.ViewModels.ClientOption;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.FileProcessingAccess)]
public class FileProcessingController : Controller
{
    private readonly ILogger<FileProcessingController>  _logger;
    private readonly IClientService                     _clientService;
    private readonly IClientPackageService              _packageService;
    private readonly IValidationRuleService             _ruleService;
    private readonly ICensusProcessingService           _processingService;
    private readonly ISourceFieldService                _sourceFieldService;
    private readonly IFileRunService                    _fileRunService;
    private readonly IMemoryCache                       _cache;
    private readonly IAutoApprovalService               _autoApproval;
    private readonly IServiceScopeFactory               _scopes;

    // files above this size are checked and processed in the background job (a column check would otherwise keep the user waiting)
    private const long LargeFileBytes = 5_000_000;

    // all background jobs of the running website (independent of any browser page, so they keep going when a user leaves or closes the browser)
    private static readonly ConcurrentDictionary<string, ProcessingJob> AllJobs = new();

    private static readonly MemoryCacheEntryOptions CacheOpts =
        new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromMinutes(30));

    public FileProcessingController(
        ILogger<FileProcessingController>  logger,
        IClientService                     clientService,
        IClientPackageService              packageService,
        IValidationRuleService             ruleService,
        ICensusProcessingService           processingService,
        ISourceFieldService                sourceFieldService,
        IFileRunService                    fileRunService,
        IMemoryCache                       cache,
        IAutoApprovalService               autoApproval,
        IServiceScopeFactory               scopes)
    {
        _scopes             = scopes;
        _autoApproval       = autoApproval;
        _logger             = logger;
        _clientService      = clientService;
        _packageService     = packageService;
        _ruleService        = ruleService;
        _processingService  = processingService;
        _sourceFieldService = sourceFieldService;
        _fileRunService     = fileRunService;
        _cache              = cache;
    }

    // ── STEP 1 — Select Client ──────────────────────────────────────────────

    // GET /FileProcessing
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "File Processing";

        var clients = await _clientService.GetActiveClientsAsync();
        clients = clients.Where(c => CDIM.Web.Filters.ClientScope.Has(User, c.Name));   // only the user's clients
        var vm = new SelectClientViewModel
        {
            Clients = clients.Select(c => new ClientOption
            {
                ClientId  = c.ClientId,
                Name      = c.Name,
                SftpPath  = c.DefaultSftpInboundPath ?? string.Empty,
                Emoji     = "📁"
            }).ToList()
        };
        return View("SelectClient", vm);
    }

    // GET /FileProcessing/GetPackages?clientId=1  (AJAX)
    [HttpGet]
    public async Task<IActionResult> GetPackages(int clientId)
    {
        var packages = await _packageService.GetPackagesAsync(clientId);
        var result = packages.Where(p => p.IsActive).Select(p => new
        {
            packageId   = p.ClientPackageId,
            packageName = p.PackageName,
            isDefault   = p.IsDefault
        });
        return Json(result);
    }

    // POST /FileProcessing/SelectClient
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SelectClient(SelectClientViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        return RedirectToAction("Upload", new
        {
            clientId  = vm.SelectedClientId,
            packageId = vm.SelectedPackageId
        });
    }

    // ── STEP 2 — Upload ──────────────────────────────────────────────────────

    // GET /FileProcessing/Upload?clientId=1&packageId=2
    [HttpGet]
    public async Task<IActionResult> Upload(int clientId, int packageId)
    {
        ViewData["Title"] = "File Processing";

        var client  = await _clientService.GetClientAsync(clientId);
        var package = await _packageService.GetPackageAsync(packageId);

        // Load recent runs for this client from DB
        var recentRuns = await _fileRunService.GetRecentRunsAsync(clientId, 5);

        var vm = new UploadViewModel
        {
            ClientId    = clientId,
            PackageId   = packageId,
            ClientName  = client?.Name  ?? "Unknown",
            PackageName = package?.PackageName ?? "Unknown",
            RecentRuns  = recentRuns.Select(r => new RecentRun
            {
                FileName = r.OriginalFileName,
                Records  = r.RecordCount,
                Status   = r.Status
            }).ToList()
        };
        return View("Upload", vm);
    }

    // Re-shows the Upload step after an error with the client, package and recent history filled in again
    // (the posted form only carries the ids, so these must be reloaded or the page comes back empty).
    private async Task<IActionResult> UploadViewAsync(UploadViewModel vm)
    {
        var client  = await _clientService.GetClientAsync(vm.ClientId);
        var package = await _packageService.GetPackageAsync(vm.PackageId);
        var recent  = await _fileRunService.GetRecentRunsAsync(vm.ClientId, 5);
        vm.ClientName  = client?.Name ?? "Unknown";
        vm.PackageName = package?.PackageName ?? "Unknown";
        vm.RecentRuns  = recent.Select(r => new RecentRun
        {
            FileName = r.OriginalFileName,
            Records  = r.RecordCount,
            Status   = r.Status
        }).ToList();
        return View("Upload", vm);
    }

    // POST /FileProcessing/Upload
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(209_715_200)]  // 200 MB (large census files)
    [RequestFormLimits(MultipartBodyLengthLimit = 209_715_200)]
    public async Task<IActionResult> Upload(UploadViewModel vm)
    {
        ViewData["Title"] = "File Processing";

        if (!ModelState.IsValid) return await UploadViewAsync(vm);
        if (vm.File == null || vm.File.Length == 0)
        {
            ModelState.AddModelError("File", "Please choose a file.");
            return await UploadViewAsync(vm);
        }

        _logger.LogInformation("Processing file {FileName} for client {ClientId}, package {PackageId}",
            vm.File.FileName, vm.ClientId, vm.PackageId);

        try
        {
            // ── Column validation ───────────────────────────────────────────
            var sourceFields = (await _sourceFieldService.GetFieldsAsync(vm.PackageId)).ToList();
            if (sourceFields.Count > 0 && vm.File.Length <= LargeFileBytes)   // big files are checked in the background job instead
            {
                List<string> fileHeaders;
                await using (var headerStream = vm.File.OpenReadStream())
                {
                    using var wb = new XLWorkbook(headerStream);
                    var ws = wb.Worksheets.First();
                    fileHeaders = ws.Row(1).CellsUsed()
                        .Select(c => c.GetString().Trim())
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToList();
                }

                var expectedNames  = sourceFields.Select(f => f.FieldName.Trim().ToLowerInvariant()).ToHashSet();
                var fileHeadersLow = fileHeaders.Select(h => h.ToLowerInvariant()).ToList();

                var missing = sourceFields
                    .Select(f => f.FieldName.Trim())
                    .Where(n => !fileHeadersLow.Contains(n.ToLowerInvariant()))
                    .ToList();

                var extra = fileHeaders
                    .Where(h => !expectedNames.Contains(h.ToLowerInvariant()))
                    .ToList();

                if (missing.Count > 0 || extra.Count > 0)
                {
                    var parts = new List<string>();
                    if (missing.Count > 0)
                        parts.Add($"Missing columns: {string.Join(", ", missing)}");
                    if (extra.Count > 0)
                        parts.Add($"Unexpected columns: {string.Join(", ", extra)}");

                    ModelState.AddModelError("File",
                        $"Column mismatch — the uploaded file does not match the configured source fields. " +
                        string.Join(". ", parts) + ".");
                    return await UploadViewAsync(vm);
                }
            }
            // ── End column validation ───────────────────────────────────────

            // ── Large files: process in the background and show the progress on its own screen ──
            // the upload is saved to a temporary file because the request (and its stream) ends right after the redirect
            string jobId   = Guid.NewGuid().ToString("N");
            string jobDir  = Path.Combine(Path.GetTempPath(), "CDIM", "jobs");
            Directory.CreateDirectory(jobDir);
            string jobFile = Path.Combine(jobDir, jobId + Path.GetExtension(vm.File.FileName));
            await using (var fs = System.IO.File.Create(jobFile))
                await vm.File.CopyToAsync(fs);

            var job = new ProcessingJob
            {
                JobId = jobId, Owner = User.Identity!.Name!, FileName = vm.File.FileName,
                ClientId = vm.ClientId, PackageId = vm.PackageId,
                ClientName = (await _clientService.GetClientAsync(vm.ClientId))?.Name ?? string.Empty,
                PackageName = (await _packageService.GetPackageAsync(vm.PackageId))?.PackageName ?? string.Empty,
                StartedAt = DateTime.Now,
                ExpectedFields = vm.File.Length > LargeFileBytes ? sourceFields.Select(f => f.FieldName).ToList() : new List<string>()
            };
            AllJobs[jobId] = job;

            var scopes = _scopes; var cache = _cache; var logger = _logger;
            _ = Task.Run(() => RunProcessingJobAsync(scopes, cache, logger, job, jobFile));

            return RedirectToAction("Processing", new { jobId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing file {FileName}", vm.File.FileName);
            ModelState.AddModelError("", $"Processing failed: {ex.Message}");
            return await UploadViewAsync(vm);
        }
    }

    // ── Background processing ────────────────────────────────────────────────

    // Same column check as the Upload step (missing / unexpected columns), for files checked in the background
    private static string? HeaderMismatch(Stream stream, List<string> expected)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var fileHeaders = ws.Row(1).CellsUsed().Select(c => c.GetString().Trim()).Where(x => !string.IsNullOrEmpty(x)).ToList();
        var expLow  = expected.Select(f => f.Trim().ToLowerInvariant()).ToHashSet();
        var fileLow = fileHeaders.Select(h => h.ToLowerInvariant()).ToList();
        var missing = expected.Select(f => f.Trim()).Where(n => !fileLow.Contains(n.ToLowerInvariant())).ToList();
        var extra   = fileHeaders.Where(h => !expLow.Contains(h.ToLowerInvariant())).ToList();
        if (missing.Count == 0 && extra.Count == 0) return null;
        var parts = new List<string>();
        if (missing.Count > 0) parts.Add("Missing columns: " + string.Join(", ", missing));
        if (extra.Count > 0)   parts.Add("Unexpected columns: " + string.Join(", ", extra));
        return "Column mismatch — the uploaded file does not match the configured source fields. " + string.Join(". ", parts) + ".";
    }

    private bool CanSee(ProcessingJob j) => j.Owner == User.Identity!.Name || User.IsInRole("Admin");

    private static string PhaseOf(ProcessingJob job)
    {
        int p = job.Percent;
        return job.Status != "Running" ? job.Status
             : p < 5  ? "Reading the file"
             : p < 85 ? "Validating rows"
             : p < 92 ? "Building the scrubbed file"
             : "Saving the results";
    }

    // GET /FileProcessing/Processing?jobId=xxx  — progress screen of one file
    [HttpGet]
    public IActionResult Processing(string jobId)
    {
        ViewData["Title"] = "File Processing";
        if (!AllJobs.TryGetValue(jobId ?? string.Empty, out var job) || !CanSee(job))
        {
            TempData["Error"] = "This processing job was not found. It may have been cleared after a restart. Please upload the file again.";
            return RedirectToAction("Jobs");
        }
        return View("Processing", job);
    }

    // GET /FileProcessing/ProcessingStatus?jobId=xxx  (AJAX, polled by the progress screen)
    [HttpGet]
    public IActionResult ProcessingStatus(string jobId)
    {
        if (!AllJobs.TryGetValue(jobId ?? string.Empty, out var job) || !CanSee(job))
            return Json(new { status = "Missing", message = "This processing job was not found. It may have been cleared after a restart." });

        return Json(new
        {
            status  = job.Status,            // Running | Done | Failed
            percent = job.Status == "Done" ? 100 : Math.Min(job.Percent, 99),
            phase   = PhaseOf(job),
            elapsed = (int)((job.FinishedAt ?? DateTime.Now) - job.StartedAt).TotalSeconds,
            message = job.Message,
            redirect = job.Status == "Done" ? Url.Action("Validate", new { runKey = job.RunKey }) : null
        });
    }

    // GET /FileProcessing/Jobs  — every file being processed (and the recent ones)
    [HttpGet]
    public IActionResult Jobs()
    {
        ViewData["Title"] = "Processing Queue";
        return View("Jobs");
    }

    // GET /FileProcessing/JobsStatus  (AJAX)
    [HttpGet]
    public IActionResult JobsStatus(string? from = null, string? to = null)
    {
        DateTime? dFrom = DateTime.TryParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var fd) ? fd.Date : null;
        DateTime? dTo   = DateTime.TryParseExact(to,   "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var td) ? td.Date : null;
        // forget finished jobs after a day
        foreach (var old in AllJobs.Values.Where(j => j.FinishedAt.HasValue && j.FinishedAt.Value < DateTime.Now.AddHours(-24)).ToList())
            AllJobs.TryRemove(old.JobId, out _);

        var visibleJobs = AllJobs.Values.Where(CanSee).ToList();
        int runningNow = visibleJobs.Count(j => j.Status == "Running");   // the leave-warning counts every running file, whatever the date filter
        // date filter on the list (a file still running is always listed)
        if (dFrom.HasValue || dTo.HasValue)
        {
            var f = (dFrom ?? dTo!.Value).Date; var t2 = (dTo ?? dFrom!.Value).Date;
            if (t2 < f) (f, t2) = (t2, f);
            visibleJobs = visibleJobs.Where(j => j.Status == "Running" || (j.StartedAt >= f && j.StartedAt < t2.AddDays(1))).ToList();
        }
        var items = visibleJobs.OrderByDescending(j => j.StartedAt).Select(j => new
        {
            jobId    = j.JobId,
            file     = j.FileName,
            client   = j.ClientName,
            package  = j.PackageName,
            owner    = j.Owner,
            status   = j.Status,
            percent  = j.Status == "Done" ? 100 : Math.Min(j.Percent, 99),
            phase    = PhaseOf(j),
            started  = j.StartedAt.ToString("MMM d, HH:mm:ss"),
            elapsed  = (int)((j.FinishedAt ?? DateTime.Now) - j.StartedAt).TotalSeconds,
            message  = j.Message,
            progressUrl = Url.Action("Processing", new { jobId = j.JobId }),
            resultUrl   = j.Status == "Done" ? Url.Action("Validate", new { runKey = j.RunKey }) : null,
            retryUrl    = j.Status == "Failed" ? Url.Action("Upload", new { clientId = j.ClientId, packageId = j.PackageId }) : null
        }).ToList();
        return Json(new { running = runningNow, items });
    }

    // Runs on a background thread (own DI scope / DB connection); the page that started it is already gone
    private static async Task RunProcessingJobAsync(
        IServiceScopeFactory scopes, IMemoryCache cache, ILogger logger, ProcessingJob job, string tempFile)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var proc  = scope.ServiceProvider.GetRequiredService<ICensusProcessingService>();
            var runs  = scope.ServiceProvider.GetRequiredService<IFileRunService>();
            var notes = scope.ServiceProvider.GetRequiredService<INotificationService>();

            try
            {
                if (job.ExpectedFields.Count > 0)
                {
                    string? mismatch;
                    await using (var hs = System.IO.File.OpenRead(tempFile))
                        mismatch = HeaderMismatch(hs, job.ExpectedFields);
                    if (mismatch != null) throw new InvalidOperationException(mismatch);
                }
                job.Percent = 2;

                ProcessingResult result;
                await using (var fs = System.IO.File.OpenRead(tempFile))
                    result = await proc.ProcessAsync(fs, job.FileName, job.PackageId, default, new JobProgress(job));

                job.Percent = 96;
                string? outputFilePath = null;
                if (result.ScrubbedFileBytes.Length > 0 && !string.IsNullOrEmpty(result.ScrubbedFileName))
                {
                    string outputDir = Path.Combine(Path.GetTempPath(), "CDIM", "output", Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(outputDir);
                    outputFilePath = Path.Combine(outputDir, result.ScrubbedFileName);
                    await System.IO.File.WriteAllBytesAsync(outputFilePath, result.ScrubbedFileBytes);
                }

                job.Percent = 98;
                int fileRunId = await runs.SaveProcessingResultAsync(
                    job.ClientId, job.FileName, result, job.Owner, outputFilePath, job.PackageId);

                // work out the Review-screen totals now, so the first click on Review in the Approval Queue is instant
                try { await scope.ServiceProvider.GetRequiredService<IDashboardService>().GetActivityDetailAsync(fileRunId); }
                catch (Exception ex) { logger.LogWarning(ex, "Review totals for file run {Id} could not be prepared", fileRunId); }

                // the results stay available for 6 hours so the user can come back to them
                var runKey = $"run_{job.Owner}_{Guid.NewGuid():N}";
                var opts = new MemoryCacheEntryOptions().SetSlidingExpiration(TimeSpan.FromHours(6));
                cache.Set(runKey, result, opts);
                cache.Set($"{runKey}_dbId", fileRunId, opts);

                job.RunKey     = runKey;
                job.Percent    = 100;
                job.FinishedAt = DateTime.Now;
                job.Status     = "Done";
                logger.LogInformation("Background processing of {File} finished in {Sec}s ({Rows} rows)",
                    job.FileName, (int)(job.FinishedAt.Value - job.StartedAt).TotalSeconds, result.TotalRecords);

                await notes.AddAsync("info", job.FileName + " finished processing",
                    $"{result.TotalRecords:N0} rows · {result.ErrorCount:N0} errors · {result.WarningCount:N0} warnings. Open it to review and submit.",
                    job.PackageId, fileRunId, "File processing", "/FileProcessing/Validate?runKey=" + runKey);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background processing of {File} failed", job.FileName);
                job.Message    = "Processing failed: " + ex.Message;
                job.FinishedAt = DateTime.Now;
                job.Status     = "Failed";
                await notes.AddAsync("error", job.FileName + " could not be processed", ex.Message,
                    job.PackageId, null, "File processing", "/FileProcessing/Jobs");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Background processing of {File} failed", job.FileName);
            job.Message    = "Processing failed: " + ex.Message;
            job.FinishedAt = DateTime.Now;
            job.Status     = "Failed";
        }
        finally
        {
            try { System.IO.File.Delete(tempFile); } catch { /* temp file only */ }
        }
    }

    // ── STEP 3 — Validate ───────────────────────────────────────────────────

    // GET /FileProcessing/Validate?runKey=xxx
    [HttpGet]
    public IActionResult Validate(string runKey)
    {
        ViewData["Title"] = "File Processing";

        if (!_cache.TryGetValue<ProcessingResult>(runKey, out var result) || result == null)
        {
            TempData["Error"] = "Processing result not found or expired. Please upload again.";
            return RedirectToAction("Index");
        }

        var vm = new ValidateViewModel
        {
            FileRunId    = _cache.TryGetValue<int>($"{runKey}_dbId", out var dbId) ? dbId : 0,
            FileName     = result.ScrubbedFileName,
            IsComplete   = true,
            RecordCount  = result.TotalRecords,
            ValidRecords = result.ValidRecords,
            ErrorCount   = result.ErrorCount,
            WarningCount = result.WarningCount,
            Rules = result.RuleResults.Select(r => new ValidationRuleResult
            {
                RuleCode    = r.RuleCode,
                RuleName    = r.RuleName,
                Description = r.Description,
                Status      = r.Status,
                FailCount   = r.FailCount
            }).ToList()
        };

        ViewData["RunKey"] = runKey;
        return View("Validate", vm);
    }

    // ── STEP 4 — Review & Submit ────────────────────────────────────────────

    // GET /FileProcessing/ReviewSubmit?runKey=xxx
    [HttpGet]
    public IActionResult ReviewSubmit(string runKey)
    {
        ViewData["Title"] = "File Processing";

        if (!_cache.TryGetValue<ProcessingResult>(runKey, out var result) || result == null)
        {
            TempData["Error"] = "Processing result not found or expired. Please upload again.";
            return RedirectToAction("Index");
        }

        var vm = new ReviewSubmitViewModel
        {
            FileRunId        = _cache.TryGetValue<int>($"{runKey}_dbId", out var dbId) ? dbId : 0,
            FileName         = result.ScrubbedFileName,
            TotalRecords     = result.TotalRecords,
            ValidRecords     = result.ValidRecords,
            ErrorCount       = result.ErrorCount,
            WarningCount     = result.WarningCount,
            CanSubmit        = result.ErrorCount == 0 || result.ValidRecords > 0,
            ScrubbedFileName = result.ScrubbedFileName,
            ErrorFileName    = result.ErrorFileName
        };

        ViewData["RunKey"] = runKey;
        return View("ReviewSubmit", vm);
    }

    // ── Download endpoints ───────────────────────────────────────────────────

    // GET /FileProcessing/Download?runKey=xxx&type=scrubbed|errors
    [HttpGet]
    public IActionResult Download(string runKey, string type)
    {
        if (!_cache.TryGetValue<ProcessingResult>(runKey, out var result) || result == null)
            return NotFound("File not found or session expired.");

        switch (type.ToLowerInvariant())
        {
            case "scrubbed":
                return this.File(result.ScrubbedFileBytes,
                    result.ScrubbedContentType,
                    result.ScrubbedFileName);
            case "errors":
                return this.File(result.ErrorReportBytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    result.ErrorFileName);
            default:
                return BadRequest("Invalid file type. Use 'scrubbed' or 'errors'.");
        }
    }

    // POST /FileProcessing/Submit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string runKey)
    {
        // Retrieve the DB record id saved during Upload
        if (_cache.TryGetValue<int>($"{runKey}_dbId", out var fileRunId) && fileRunId > 0)
        {
            await _fileRunService.SubmitForApprovalAsync(fileRunId);
            _logger.LogInformation(
                "FileRun {FileRunId} submitted for approval by {User}", fileRunId, User.Identity?.Name);

            // submitted: this file is no longer in the Processing Queue
            foreach (var done in AllJobs.Values.Where(j => j.RunKey == runKey).ToList())
                AllJobs.TryRemove(done.JobId, out _);

            // no errors and no warnings: approved directly and the scrubbed file is saved to the Output Folder
            if (_cache.TryGetValue<ProcessingResult>(runKey, out var pr) && pr != null)
            {
                var auto = await _autoApproval.TryAutoApproveAsync(fileRunId, pr.TotalRecords, pr.ErrorCount, pr.WarningCount);
                if (auto.Approved)
                {
                    TempData[auto.Delivered ? "Success" : "Warning"] = $"File #{fileRunId}: {auto.Message}";
                    return RedirectToAction("Index", "Dashboard");
                }
            }
        }
        else
        {
            _logger.LogWarning(
                "Submit called with runKey {RunKey} but no DB id found in cache", runKey);
        }

        TempData["Success"] = "File submitted for approval.";
        return RedirectToAction("Index", "Approval");
    }
}

/// <summary>State of one background file-processing job (kept in memory while it runs).</summary>
public class ProcessingJob
{
    public string    JobId       { get; set; } = string.Empty;
    public string    Owner       { get; set; } = string.Empty;
    public string    FileName    { get; set; } = string.Empty;
    public string    ClientName  { get; set; } = string.Empty;
    public string    PackageName { get; set; } = string.Empty;
    public int       ClientId    { get; set; }
    public int       PackageId   { get; set; }
    public DateTime  StartedAt   { get; set; }
    public DateTime? FinishedAt  { get; set; }
    public volatile string Status = "Running";      // Running | Done | Failed
    public volatile int    Percent;
    public List<string> ExpectedFields { get; set; } = new();   // source columns to verify (large files only)
    public string?   RunKey      { get; set; }
    public string    Message     { get; set; } = string.Empty;
}

internal sealed class JobProgress : IProgress<int>
{
    private readonly ProcessingJob _job;
    public JobProgress(ProcessingJob job) { _job = job; }
    public void Report(int value) { if (value > _job.Percent) _job.Percent = value; }
}
