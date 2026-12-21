using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CDIM.Web.Models.ViewModels;
using CDIM.Core.Models;
using CDIM.Core.Interfaces.Services;
using System.Net.Sockets;
using System.Text.Json;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.PackageConfigAccess)]   // Admin, PackageManager
public class PackageConfigController : Controller
{
    private readonly ILogger<PackageConfigController> _logger;
    private readonly IClientPackageService            _packageService;
    private readonly IOutputColumnService             _ocSvc;
    private readonly IValidationRuleService           _ruleSvc;
    private readonly ISourceFieldService              _fieldSvc;
    private readonly IClientService                   _clientSvc;
    private readonly IPackageHistoryService           _history;
    private readonly ISftpTestService                 _sftpTest;
    private readonly IPickupService                   _pickup;

    public PackageConfigController(
        ILogger<PackageConfigController> logger,
        IClientPackageService            packageService,
        IOutputColumnService             ocSvc,
        IValidationRuleService           ruleSvc,
        ISourceFieldService              fieldSvc,
        IClientService                   clientSvc,
        IPackageHistoryService           history,
        ISftpTestService                 sftpTest,
        IPickupService                   pickup)
    {
        _logger         = logger;
        _packageService = packageService;
        _ocSvc          = ocSvc;
        _ruleSvc        = ruleSvc;
        _fieldSvc       = fieldSvc;
        _clientSvc      = clientSvc;
        _history        = history;
        _sftpTest       = sftpTest;
        _pickup         = pickup;
    }

    // Client dropdown on Package Settings: all active clients (plus the package's current client if inactive)
    private async Task LoadClientOptionsAsync(int currentClientId)
    {
        var all = await _clientSvc.GetAllClientsAsync();
        ViewBag.ClientOptions = all
            .Where(c => c.IsActive || c.ClientId == currentClientId)
            .OrderBy(c => c.Name)
            .Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(
                c.Name + (c.IsActive ? string.Empty : " (inactive)"), c.ClientId.ToString(), c.ClientId == currentClientId))
            .ToList();
    }

    // GET /PackageConfig
    public IActionResult Index() => RedirectToAction("List");

    // GET /PackageConfig/List
    [HttpGet]
    public async Task<IActionResult> List(string? search, string? client, string? status)
    {
        ViewData["Title"] = "Packages";

        var allRows = (await _packageService.GetAllPackagesAsync())
            .Where(r => CDIM.Web.Filters.ClientScope.Has(User, r.ClientName))   // only the user's clients
            .ToList();

        // Load rule counts in parallel for all packages
        var ruleCounts = await Task.WhenAll(
            allRows.Select(async r =>
            {
                var rules = (await _ruleSvc.GetRulesAsync(r.ClientPackageId)).ToList();
                return new
                {
                    r.ClientPackageId,
                    Critical = rules.Count(x => x.IsActive && string.Equals(x.Severity, "Critical", StringComparison.OrdinalIgnoreCase)),
                    Warning  = rules.Count(x => x.IsActive && !string.Equals(x.Severity, "Critical", StringComparison.OrdinalIgnoreCase)),
                };
            }));
        var ruleCountMap = ruleCounts.ToDictionary(x => x.ClientPackageId);

        var allItems = allRows.Select(r => new PackageListItem
        {
            PackageId          = r.ClientPackageId,
            ClientId           = r.ClientId,
            ClientName         = r.ClientName,
            PackageName        = r.PackageName,
            InboundFilePattern = r.SftpInboundPath,
            IsActive           = r.IsActive,
            LastRunStatus      = r.LastRunStatus ?? "Never",
            LastRunWarnings    = r.LastRunWarnCount ?? 0,
            LastRunAt          = r.LastRunAt,
            CriticalRules      = ruleCountMap.TryGetValue(r.ClientPackageId, out var rc) ? rc.Critical : 0,
            WarningRules       = ruleCountMap.TryGetValue(r.ClientPackageId, out var rw) ? rw.Warning  : 0,
        }).ToList();

        var filtered = allItems.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(search))
            filtered = filtered.Where(i =>
                i.PackageName.Contains(search, StringComparison.OrdinalIgnoreCase)      ||
                i.ClientName.Contains(search, StringComparison.OrdinalIgnoreCase)       ||
                i.InboundFilePattern.Contains(search, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrEmpty(client) && client != "All clients")
            filtered = filtered.Where(i => i.ClientName == client);

        var effectiveStatus = string.IsNullOrEmpty(status) ? "All" : status;
        if (effectiveStatus != "All")
            filtered = filtered.Where(i => effectiveStatus == "Active" ? i.IsActive : !i.IsActive);

        var vm = new PackageListViewModel
        {
            Items         = filtered.ToList(),
            AllClients    = allItems.Select(i => i.ClientName).Distinct().OrderBy(x => x).ToList(),
            TotalActive   = allItems.Count(i => i.IsActive),
            TotalInactive = allItems.Count(i => !i.IsActive),
            FilterClient  = client ?? "All clients",
            FilterStatus  = effectiveStatus,
            Search        = search ?? string.Empty,
        };
        return View("List", vm);
    }

    // GET /PackageConfig/Client/{clientPackageId}
    [HttpGet]
    public async Task<IActionResult> Client(int clientPackageId)
    {
        ViewData["Title"] = "Edit Package";

        var pkg = await _packageService.GetPackageAsync(clientPackageId);
        if (pkg == null)
            return NotFound($"Package {clientPackageId} not found.");

        var allPackages = (await _packageService.GetAllPackagesAsync())
            .Select(r => new PackageConfigSummary
            {
                ClientPackageId = r.ClientPackageId,
                ClientId        = r.ClientId,
                ClientName      = r.ClientName,
                PackageName     = r.PackageName,
                IsActive        = r.IsActive,
            })
            .ToList();

        var vm = MapToViewModel(pkg, allPackages);
        await LoadClientOptionsAsync(pkg.ClientId);

        // Load output columns inline (no AJAX needed)
        var outputColumns = (await _ocSvc.GetColumnsAsync(clientPackageId)).ToList();
        ViewBag.OutputColumns = outputColumns;
        ViewBag.ChangeHistory = await _history.GetAsync(clientPackageId);

        ViewBag.SftpPasswordSaved = await _sftpTest.HasPasswordAsync(clientPackageId);
        ViewBag.PickupStatus      = await _pickup.GetStatusAsync(clientPackageId);

        // "Tested" only while the saved SFTP settings are the ones that passed the last test
        vm.SftpTestedAt = await _sftpTest.GetValidTestedAtAsync(clientPackageId, vm.SftpHost, vm.SftpPort,
            vm.SftpUsername, vm.SftpAuthType, vm.SftpPickupFolder, vm.SftpArchiveFolder, vm.SftpOutputFolder);

        // ── Status bar counts (all from the database) ────────────────────────
        var sourceFields = (await _fieldSvc.GetFieldsAsync(clientPackageId)).ToList();
        var activeRules  = (await _ruleSvc.GetRulesAsync(clientPackageId)).Where(r => r.IsActive).ToList();
        var isCritical   = (ValidationRule r) => string.Equals(r.Severity, "Critical", StringComparison.OrdinalIgnoreCase);

        vm.SourceColumnCount  = sourceFields.Count;
        vm.CriticalRuleCount  = activeRules.Count(isCritical);
        vm.WarningRuleCount   = activeRules.Count(r => !isCritical(r));
        vm.UnattachedRuleCount = activeRules.Count(r => !RuleIsAttached(r, outputColumns, sourceFields));
        vm.OutputColumnCount  = outputColumns.Count(IsColumnMapped);

        return View("Index", vm);
    }

    // GET /PackageConfig/NewPackage
    [HttpGet]
    public async Task<IActionResult> NewPackage()
    {
        ViewData["Title"] = "New Package";

        var allPackages = (await _packageService.GetAllPackagesAsync())
            .Select(r => new PackageConfigSummary
            {
                ClientPackageId = r.ClientPackageId,
                ClientId        = r.ClientId,
                ClientName      = r.ClientName,
                PackageName     = r.PackageName,
                IsActive        = r.IsActive,
            })
            .ToList();

        ViewBag.AllClients = allPackages
            .GroupBy(p => p.ClientId)
            .Select(g => g.First())
            .OrderBy(p => p.ClientName)
            .ToList();

        var vm = new PackageConfigDetailViewModel
        {
            ClientPackageId = 0,
            IsActive        = true,
            SftpPort        = 22,
            FileType        = "Excel",
            HeaderRow       = "FirstRow",
            FileEncoding    = "Windows-1252",
            OutputFormat    = "Excel",
            SftpAuthType    = "Password",
            PickupTimeZone  = "America/Los_Angeles",
            OtherClients    = allPackages,
        };

        await LoadClientOptionsAsync(0);
        ViewBag.OutputColumns = new System.Collections.Generic.List<object>();
        return View("Index", vm);
    }

    // Same rules the screen checks while the user types, enforced again on the server.
    private void ValidatePackageSettings(PackageConfigDetailViewModel vm)
    {
        void Err(string key, string msg)
        {
            if (!ModelState.TryGetValue(key, out var e) || e.Errors.Count == 0)
                ModelState.AddModelError(key, msg);
        }
        static string Norm(string? p) => (p ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        void Path(string key, string? val, bool required, string why)
        {
            val = val?.Trim() ?? "";
            if (val.Length == 0) { if (required) Err(key, why); return; }
            if (val.Contains('\\')) Err(key, "Use forward slashes (/), not backslashes.");
            else if (!val.StartsWith('/')) Err(key, "Start the path with / (for example /inbound/folder/).");
            else if (val.Contains("//")) Err(key, "Remove the double slash (//).");
        }

        var name = vm.PackageName?.Trim() ?? "";
        if (name.Length == 0) Err(nameof(vm.PackageName), "Package name is required.");
        else if (name.Length < 3) Err(nameof(vm.PackageName), "Use at least 3 characters.");
        else if (name.Length > 100) Err(nameof(vm.PackageName), "Keep the name under 100 characters.");

        if (vm.EffectiveFrom.HasValue && vm.EffectiveTo.HasValue && vm.EffectiveTo < vm.EffectiveFrom)
            Err(nameof(vm.EffectiveTo), "Must be on or after Effective From.");

        if (string.Equals(vm.FileType, "CSV", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(vm.Delimiter))
            Err(nameof(vm.Delimiter), "Choose the delimiter used in the CSV file.");

        bool scheduled = !string.IsNullOrWhiteSpace(vm.PickupDays);
        if (scheduled && string.IsNullOrWhiteSpace(vm.FileNamePattern))
            Err(nameof(vm.FileNamePattern), "Required for scheduled pickup - it tells CDIM which files to take.");
        if (scheduled && !vm.PickupTime.HasValue) Err(nameof(vm.PickupTime), "Choose the time the pickup should run.");
        if (!scheduled && vm.PickupTime.HasValue) Err(nameof(vm.PickupDays), "Select at least one day for the pickup.");

        bool host = !string.IsNullOrWhiteSpace(vm.SftpHost);
        if (!host && (scheduled || !string.IsNullOrWhiteSpace(vm.SftpPickupFolder) || !string.IsNullOrWhiteSpace(vm.SftpUsername)))
            Err(nameof(vm.SftpHost), "Enter the SFTP host name or IP address.");
        else if (host && !System.Text.RegularExpressions.Regex.IsMatch(vm.SftpHost.Trim(), @"^[A-Za-z0-9]([A-Za-z0-9.\-]*[A-Za-z0-9])?$"))
            Err(nameof(vm.SftpHost), "Enter a valid host name or IP address (no spaces or sftp:// prefix).");

        if (vm.SftpPort < 1 || vm.SftpPort > 65535) Err(nameof(vm.SftpPort), "Port must be a number between 1 and 65535.");
        if (host && string.IsNullOrWhiteSpace(vm.SftpUsername)) Err(nameof(vm.SftpUsername), "Enter the SFTP user name.");

        Path(nameof(vm.SftpPickupFolder), vm.SftpPickupFolder, host || scheduled, "Enter the folder CDIM picks files up from.");
        Path(nameof(vm.SftpArchiveFolder), vm.SftpArchiveFolder, false, "");
        Path(nameof(vm.SftpOutputFolder),  vm.SftpOutputFolder,  host, "Enter the folder approved (scrubbed) files are saved to.");
        if (!string.IsNullOrWhiteSpace(vm.SftpOutputFolder) && Norm(vm.SftpOutputFolder) == Norm(vm.SftpPickupFolder))
            Err(nameof(vm.SftpOutputFolder), "Output folder must be different from the pickup folder, or the output would be picked up again.");
        if (!string.IsNullOrWhiteSpace(vm.SftpArchiveFolder) && Norm(vm.SftpArchiveFolder) == Norm(vm.SftpPickupFolder))
            Err(nameof(vm.SftpArchiveFolder), "Archive folder must be different from the pickup folder.");
    }

    // POST /PackageConfig/Save
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(PackageConfigDetailViewModel vm)
    {
        if (vm.ClientId <= 0)
            ModelState.AddModelError(nameof(vm.ClientId), "Please select a client.");
        ValidatePackageSettings(vm);

        if (!ModelState.IsValid)
        {

            var errors = ModelState
       .Where(x => x.Value.Errors.Count > 0)
       .ToDictionary(
           kvp => kvp.Key,
           kvp => kvp.Value.Errors.Select(e =>
               string.IsNullOrEmpty(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage
           ).ToArray()
       );


            await LoadClientOptionsAsync(vm.ClientId);
            var allPackages = (await _packageService.GetAllPackagesAsync())
                .Select(r => new PackageConfigSummary
                {
                    ClientPackageId = r.ClientPackageId,
                    ClientId        = r.ClientId,
                    ClientName      = r.ClientName,
                    PackageName     = r.PackageName,
                    IsActive        = r.IsActive,
                })
                .ToList();
            vm.OtherClients = allPackages;
            ViewData["Title"] = vm.ClientPackageId == 0 ? "New Package" : "Edit Package";
            if (vm.ClientPackageId == 0)
            {
                ViewBag.AllClients = allPackages
                    .GroupBy(p => p.ClientId)
                    .Select(g => g.First())
                    .OrderBy(p => p.ClientName)
                    .ToList();
                ViewBag.OutputColumns = new System.Collections.Generic.List<object>();
            }
            return View("Index", vm);
        }

        // ── CREATE new package ────────────────────────────────────────────────
        if (vm.ClientPackageId == 0)
        {
            var newPkg = new ClientPackage
            {
                ClientId          = vm.ClientId,
                PackageName       = vm.PackageName,
                IsActive          = vm.IsActive,
                EffectiveFrom     = vm.EffectiveFrom,
                EffectiveTo       = vm.EffectiveTo,
                FileType          = vm.FileType          ?? "Excel",
                Delimiter         = vm.Delimiter         ?? string.Empty,
                HeaderRow         = vm.HeaderRow         ?? "FirstRow",
                FileEncoding      = vm.FileEncoding      ?? "Windows-1252",
                FileNamePattern   = vm.FileNamePattern   ?? string.Empty,
                GpgDecryption     = vm.GpgDecryption,
                SampleFilePath    = vm.SampleFilePath    ?? string.Empty,
                SheetNameInbound  = vm.SheetNameInbound  ?? string.Empty,
                PickupDays        = vm.PickupDays        ?? string.Empty,
                PickupTime        = vm.PickupTime,
                PickupTimeZone    = vm.PickupTimeZone    ?? "America/Los_Angeles",
                SftpHost          = vm.SftpHost          ?? string.Empty,
                SftpPort          = vm.SftpPort > 0 ? vm.SftpPort : 22,
                SftpUsername      = vm.SftpUsername      ?? string.Empty,
                SftpAuthType      = vm.SftpAuthType      ?? "Password",
                SftpPickupFolder  = vm.SftpPickupFolder  ?? string.Empty,
                SftpArchiveFolder = vm.SftpArchiveFolder ?? string.Empty,
                SftpOutputFolder  = vm.SftpOutputFolder  ?? string.Empty,
                SftpInboundPath   = vm.SftpPickupFolder  ?? string.Empty,
                SftpOutboundPath  = vm.SftpOutputFolder  ?? string.Empty,
                OutputFileName    = vm.OutputFileName    ?? string.Empty,
                OutputFormat      = vm.OutputFormat      ?? "Excel",
                OutputSheetName   = vm.OutputSheetName   ?? string.Empty,
            };

            int newId = await _packageService.AddPackageAsync(newPkg);
            await _history.LogAsync(newId, User.Identity?.Name ?? "System",
                $"Package created: {vm.PackageName}");
            await SaveTypedSftpPasswordAsync(newId);

            _logger.LogInformation("Package ({Name}) created by {User}", vm.PackageName, User.Identity?.Name);
            TempData["Success"] = $"Package \"{vm.PackageName}\" created successfully.";
            return RedirectToAction("Client", new { clientPackageId = newId });
        }

        // ── UPDATE existing package ───────────────────────────────────────────
        // Load existing record so we don't overwrite fields not in this form
        var existing = await _packageService.GetPackageAsync(vm.ClientPackageId);
        if (existing == null)
            return NotFound($"Package {vm.ClientPackageId} not found.");

        var beforeJson = JsonSerializer.Serialize(existing);
        var oldClientId = existing.ClientId;

        // Map all editable fields from ViewModel → domain model
        // ── Package Details ──────────────────────────────────────────────────
        if (vm.ClientId > 0) existing.ClientId = vm.ClientId;
        existing.PackageName      = vm.PackageName;
        existing.IsActive         = vm.IsActive;
        existing.EffectiveFrom    = vm.EffectiveFrom;
        existing.EffectiveTo      = vm.EffectiveTo;

        // ── Inbound File ─────────────────────────────────────────────────────
        existing.FileType         = vm.FileType         ?? existing.FileType;
        existing.Delimiter        = vm.Delimiter        ?? existing.Delimiter;
        existing.HeaderRow        = vm.HeaderRow        ?? existing.HeaderRow;
        existing.FileEncoding     = vm.FileEncoding     ?? existing.FileEncoding;
        existing.FileNamePattern  = vm.FileNamePattern  ?? existing.FileNamePattern;
        existing.GpgDecryption    = vm.GpgDecryption;
        existing.SampleFilePath   = vm.SampleFilePath   ?? existing.SampleFilePath;
        existing.SheetNameInbound = vm.SheetNameInbound ?? existing.SheetNameInbound;

        // ── Pickup Schedule ──────────────────────────────────────────────────
        existing.PickupDays       = vm.PickupDays       ?? existing.PickupDays;
        existing.PickupTime       = vm.PickupTime       ?? existing.PickupTime;
        existing.PickupTimeZone   = vm.PickupTimeZone   ?? existing.PickupTimeZone;

        // ── SFTP ─────────────────────────────────────────────────────────────
        existing.SftpHost         = vm.SftpHost         ?? existing.SftpHost;
        existing.SftpPort         = vm.SftpPort > 0     ? vm.SftpPort : existing.SftpPort;
        existing.SftpUsername     = vm.SftpUsername     ?? existing.SftpUsername;
        existing.SftpAuthType     = vm.SftpAuthType     ?? existing.SftpAuthType;
        existing.SftpPickupFolder = vm.SftpPickupFolder ?? existing.SftpPickupFolder;
        existing.SftpArchiveFolder= vm.SftpArchiveFolder?? existing.SftpArchiveFolder;
        existing.SftpOutputFolder = vm.SftpOutputFolder ?? existing.SftpOutputFolder;
        // keep legacy columns in sync for any code still reading them
        existing.SftpInboundPath  = vm.SftpPickupFolder ?? existing.SftpInboundPath;
        existing.SftpOutboundPath = vm.SftpOutputFolder ?? existing.SftpOutboundPath;

        // ── Output File ──────────────────────────────────────────────────────
        existing.OutputFileName   = vm.OutputFileName   ?? existing.OutputFileName;
        existing.OutputFormat     = vm.OutputFormat     ?? existing.OutputFormat;
        existing.OutputSheetName  = vm.OutputSheetName  ?? existing.OutputSheetName;

        await _packageService.UpdatePackageAsync(existing);

        // ── Change History ───────────────────────────────────────────────────
        var changes = DiffPackage(beforeJson, existing);
        if (existing.ClientId != oldClientId)
        {
            var clients = (await _clientSvc.GetAllClientsAsync()).ToDictionary(x => x.ClientId, x => x.Name);
            clients.TryGetValue(oldClientId, out var oldName);
            clients.TryGetValue(existing.ClientId, out var newName);
            changes.Insert(0, $"Client: {oldName ?? oldClientId.ToString()} \u2192 {newName ?? existing.ClientId.ToString()}");
        }
        if (changes.Count > 0)
        {
            var shown = changes.Take(3).Select(x => x.Split(':')[0]);
            await _history.LogAsync(vm.ClientPackageId, User.Identity?.Name ?? "System",
                "Package settings updated: " + string.Join(", ", shown) + (changes.Count > 3 ? $" and {changes.Count - 3} more" : ""),
                string.Join("\n", changes));
        }

        await SaveTypedSftpPasswordAsync(vm.ClientPackageId);

        _logger.LogInformation("Package {Id} ({Name}) updated by {User}",
            vm.ClientPackageId, vm.PackageName, User.Identity?.Name);

        TempData["Success"] = $"Package \"{vm.PackageName}\" saved successfully.";
        return RedirectToAction("Client", new { clientPackageId = vm.ClientPackageId });
    }

    // Lists "Field: old → new" for every package property that changed (secrets and bookkeeping excluded)
    private static List<string> DiffPackage(string beforeJson, object after)
    {
        var result = new List<string>();
        var skip = new System.Text.RegularExpressions.Regex(
            "Password|Secret|Passphrase|PrivateKey|CreatedAt|UpdatedAt|ModifiedAt|^ClientId$|^ClientName$|^SftpInboundPath$|^SftpOutboundPath$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var before = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(beforeJson) ?? new();
        var now    = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(after)) ?? new();

        foreach (var (name, newVal) in now)
        {
            if (skip.IsMatch(name)) continue;
            if (newVal.ValueKind is JsonValueKind.Object or JsonValueKind.Array) continue;
            before.TryGetValue(name, out var oldVal);

            string o = oldVal.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? "" : oldVal.ToString();
            string n = newVal.ValueKind is JsonValueKind.Null ? "" : newVal.ToString();
            if (o == n) continue;

            var label = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
            result.Add($"{label}: {(o.Length == 0 ? "(blank)" : o)} \u2192 {(n.Length == 0 ? "(blank)" : n)}");
        }
        return result;
    }

    // Saves the password typed in the SFTP card (encrypted). Blank keeps the one already saved.
    private async Task SaveTypedSftpPasswordAsync(int clientPackageId)
    {
        var typed = Request.Form["SftpSavedPassword"].ToString();
        if (string.IsNullOrEmpty(typed) || clientPackageId <= 0) return;
        try
        {
            await _sftpTest.SavePasswordAsync(clientPackageId, typed, User.Identity?.Name);
            await _history.LogAsync(clientPackageId, User.Identity?.Name ?? "System", "SFTP password updated");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SFTP password for package {Id} could not be saved", clientPackageId);
            TempData["Error"] = "The package was saved, but the SFTP password could not be saved. Run script 014_PackageSftpCredential.sql.";
        }
    }

    // POST /PackageConfig/RunPickupNow - manual pickup of one package (same steps as the scheduled job)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunPickupNow(int clientPackageId)
    {
        var r = await _pickup.RunPackageAsync(clientPackageId, "Manual", null, HttpContext.RequestAborted);
        return Json(new { success = r.Success, message = r.Message, found = r.FilesFound, processed = r.Processed, failed = r.Failed });
    }

    // POST /PackageConfig/ClearSftpPassword
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearSftpPassword(int clientPackageId)
    {
        await _sftpTest.ClearPasswordAsync(clientPackageId);
        await _history.LogAsync(clientPackageId, User.Identity?.Name ?? "System", "SFTP password removed");
        return Json(new { success = true });
    }

    // POST /PackageConfig/BrowseSftp - lists one folder of the SFTP server (read-only)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BrowseSftp(
        string host, int port, string username, string authType,
        string? password = null, string? privateKey = null, string? passphrase = null,
        string? path = null, int clientPackageId = 0)
    {
        var result = await _sftpTest.BrowseAsync(new SftpTestRequest
        {
            ClientPackageId = clientPackageId,
            Host = host ?? string.Empty, Port = port, Username = username ?? string.Empty,
            AuthType = authType ?? "Password", Password = password, PrivateKey = privateKey, Passphrase = passphrase
        }, path);

        return Json(new
        {
            success = result.Success,
            message = result.Message,
            path    = result.Path,
            parent  = result.Parent,
            entries = result.Entries.Select(e => new
            {
                name = e.Name, path = e.Path, isDirectory = e.IsDirectory, size = e.Size,
                modified = e.Modified.ToString("yyyy-MM-dd HH:mm")
            })
        });
    }

    // POST /PackageConfig/TestConnection
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection(
        string host, int port, string username, string authType,
        string? password = null, string? privateKey = null, string? passphrase = null,
        string? pickupFolder = null, string? archiveFolder = null, string? outputFolder = null,
        int clientPackageId = 0)
    {
        var request = new SftpTestRequest
        {
            ClientPackageId = clientPackageId,
            Host = host ?? string.Empty, Port = port, Username = username ?? string.Empty,
            AuthType = authType ?? "Password", Password = password, PrivateKey = privateKey, Passphrase = passphrase,
            PickupFolder = pickupFolder ?? string.Empty, ArchiveFolder = archiveFolder ?? string.Empty,
            OutputFolder = outputFolder ?? string.Empty,
        };

        var result = await _sftpTest.TestAsync(request);
        await _sftpTest.SaveResultAsync(clientPackageId, request, result);

        // never log the password / key
        _logger.LogInformation("SFTP test for {Host}:{Port} as {SftpUser} by {User}: {Outcome}",
            request.Host, request.Port, request.Username, User.Identity?.Name, result.Success ? "passed" : "failed");

        return Json(new
        {
            success  = result.Success,
            message  = result.Message,
            testedAt = result.TestedAt.ToString("MMM d, HH:mm"),
            steps    = result.Steps.Select(s => new { name = s.Name, ok = s.Ok, detail = s.Detail })
        });
    }

    // ── Output Column CRUD (called from inline panel JS) ─────────────────────

    // POST /PackageConfig/SaveOutputColumn
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveOutputColumn(
        int?   outputColumnId,
        int    clientPackageId,
        string outputColumnName,
        string columnType  = "Text",
        string sourceField = "")
    {
        if (string.IsNullOrWhiteSpace(outputColumnName))
            return Json(new { success = false, message = "Column Name is required." });

        if (outputColumnId.HasValue && outputColumnId.Value > 0)
        {
            var existing = await _ocSvc.GetColumnAsync(outputColumnId.Value);
            if (existing == null)
                return Json(new { success = false, message = "Column not found." });
            existing.OutputColumnName = outputColumnName.Trim();
            existing.ColumnType       = columnType ?? "Text";
            existing.SourceField      = sourceField?.Trim() ?? string.Empty;
            await _ocSvc.UpdateColumnAsync(existing);
            return Json(new { success = true });
        }
        else
        {
            var col = new OutputColumn
            {
                ClientPackageId  = clientPackageId,
                OutputColumnName = outputColumnName.Trim(),
                ColumnType       = columnType ?? "Text",
                SourceField      = sourceField?.Trim() ?? string.Empty,
                ConversionConfig = "{}",
                IsActive         = true
            };
            var newId = await _ocSvc.AddColumnAsync(col);
            return Json(new { success = true, id = newId });
        }
    }

    // POST /PackageConfig/DeleteOutputColumn
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteOutputColumn(int outputColumnId)
    {
        var existing = await _ocSvc.GetColumnAsync(outputColumnId);
        if (existing == null)
            return Json(new { success = false, message = "Column not found." });
        await _ocSvc.DeleteColumnAsync(outputColumnId);
        return Json(new { success = true });
    }

    // POST /PackageConfig/ReorderOutputColumns
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReorderOutputColumns(int clientPackageId, [FromForm] int[] ids)
    {
        await _ocSvc.ReorderColumnsAsync(clientPackageId, ids);
        return Json(new { success = true });
    }

    // GET /PackageConfig/OutputColumnsJson?clientPackageId=X
    [HttpGet]
    public async Task<IActionResult> OutputColumnsJson(int clientPackageId)
    {
        var cols = await _ocSvc.GetColumnsAsync(clientPackageId);
        return Json(cols.Select(c => new {
            c.OutputColumnId,
            c.OutputColumnName,
            c.ColumnType,
            c.SourceField
        }));
    }

    // ── Private helper ───────────────────────────────────────────────────────
    private static PackageConfigDetailViewModel MapToViewModel(
        ClientPackage pkg,
        List<PackageConfigSummary> allPackages) => new()
    {
        // ── Core ─────────────────────────────────────────────────────────────
        ClientPackageId   = pkg.ClientPackageId,
        ClientId          = pkg.ClientId,
        ClientName        = pkg.ClientName,
        PackageName       = pkg.PackageName,
        IsActive          = pkg.IsActive,
        ConfigVersion     = 1,

        // ── Package Details ───────────────────────────────────────────────────
        EffectiveFrom     = pkg.EffectiveFrom,
        EffectiveTo       = pkg.EffectiveTo,

        // ── Inbound File ──────────────────────────────────────────────────────
        FileType          = pkg.FileType,
        Delimiter         = pkg.Delimiter,
        HeaderRow         = pkg.HeaderRow,
        FileEncoding      = pkg.FileEncoding,
        FileNamePattern   = pkg.FileNamePattern,
        GpgDecryption     = pkg.GpgDecryption,
        SampleFilePath    = pkg.SampleFilePath,
        SheetNameInbound  = pkg.SheetNameInbound,

        // ── Pickup Schedule ───────────────────────────────────────────────────
        PickupDays        = pkg.PickupDays,
        PickupTime        = pkg.PickupTime,
        PickupTimeZone    = pkg.PickupTimeZone,

        // ── SFTP ──────────────────────────────────────────────────────────────
        SftpHost          = pkg.SftpHost,
        SftpPort          = pkg.SftpPort,
        SftpUsername      = pkg.SftpUsername,
        SftpAuthType      = pkg.SftpAuthType,
        SftpPickupFolder  = pkg.SftpPickupFolder.Length > 0 ? pkg.SftpPickupFolder : pkg.SftpInboundPath,
        SftpArchiveFolder = pkg.SftpArchiveFolder,
        SftpOutputFolder  = pkg.SftpOutputFolder.Length > 0 ? pkg.SftpOutputFolder : pkg.SftpOutboundPath,

        // ── Output File ───────────────────────────────────────────────────────
        OutputFileName    = pkg.OutputFileName,
        OutputFormat      = pkg.OutputFormat,
        OutputSheetName   = pkg.OutputSheetName,

        OtherClients      = allPackages,
    };

    // A rule is attached when it points at an output column (Attached To), or at an output / source column through its configured field.
    private static bool RuleIsAttached(ValidationRule r, List<OutputColumn> outputs, List<SourceField> sources)
    {
        static string N(string? s) => (s ?? string.Empty).Trim().ToLowerInvariant();
        var names = new HashSet<string>(outputs.Select(o => N(o.OutputColumnName)));
        foreach (var o in outputs)
        {
            var s = N(o.SourceField);
            if (s.StartsWith("{src.") && s.EndsWith("}")) s = s[5..^1];
            if (s.Length > 0) names.Add(s);
        }
        foreach (var f in sources) names.Add(N(f.FieldName));

        if (N(r.AttachedTo).Length > 0 && names.Contains(N(r.AttachedTo))) return true;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(r.RuleConfig) ? "{}" : r.RuleConfig);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("field", out var f) && f.ValueKind == JsonValueKind.String)
                return names.Contains(N(f.GetString()));
        }
        catch (JsonException) { }
        return false;
    }

    // An output column is mapped when it has a source field, or its saved mapping writes something.
    private static bool IsColumnMapped(OutputColumn c)
    {
        if (!string.IsNullOrWhiteSpace(c.SourceField)) return true;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.ConversionConfig) ? "{}" : c.ConversionConfig);
            bool Writes(JsonElement holder) =>
                holder.ValueKind == JsonValueKind.Object &&
                holder.TryGetProperty("out", out var o) && o.ValueKind == JsonValueKind.Object &&
                o.TryGetProperty("kind", out var k) && k.GetString() is { } kind && kind != "blank";
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (doc.RootElement.TryGetProperty("branches", out var br) && br.ValueKind == JsonValueKind.Array)
                foreach (var b in br.EnumerateArray()) if (Writes(b)) return true;
            return doc.RootElement.TryGetProperty("else", out var el) && Writes(el);
        }
        catch (JsonException) { return false; }
    }
}
