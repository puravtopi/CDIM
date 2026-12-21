using ClosedXML.Excel;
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
        IAutoApprovalService               autoApproval)
    {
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
    [RequestSizeLimit(52_428_800)]  // 50 MB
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
            if (sourceFields.Count > 0)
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

            await using var stream = vm.File.OpenReadStream();
            var result = await _processingService.ProcessAsync(
                stream, vm.File.FileName, vm.PackageId);

            // ── Persist scrubbed output file to disk ────────────────────────
            string? outputFilePath = null;
            if (result.ScrubbedFileBytes.Length > 0 && !string.IsNullOrEmpty(result.ScrubbedFileName))
            {
                // own folder per run so two runs with the same output file name never overwrite each other
                string outputDir = Path.Combine(Path.GetTempPath(), "CDIM", "output", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(outputDir);
                outputFilePath = Path.Combine(outputDir, result.ScrubbedFileName);
                await System.IO.File.WriteAllBytesAsync(outputFilePath, result.ScrubbedFileBytes);
            }

            // ── Save processing result + errors to DB ───────────────────────
            int fileRunId = await _fileRunService.SaveProcessingResultAsync(
                vm.ClientId,
                vm.File.FileName,
                result,
                User.Identity!.Name!,
                outputFilePath,
                vm.PackageId);

            // Store result in cache keyed by a session-unique run key
            var runKey = $"run_{User.Identity!.Name}_{Guid.NewGuid():N}";
            _cache.Set(runKey, result, CacheOpts);
            _cache.Set($"{runKey}_dbId", fileRunId, CacheOpts);

            return RedirectToAction("Validate", new { runKey });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing file {FileName}", vm.File.FileName);
            ModelState.AddModelError("", $"Processing failed: {ex.Message}");
            return await UploadViewAsync(vm);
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
