using System.Text.Json;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CDIM.Web.Controllers;

[Authorize]
public class ClientsController_old : Controller
{
    private readonly IClientService         _clients;
    private readonly IClientPackageService  _packages;
    private readonly IValidationRuleService _rules;
    private readonly ISourceFieldService    _fields;

    public ClientsController_old(
        IClientService         clients,
        IClientPackageService  packages,
        IValidationRuleService rules,
        ISourceFieldService    fields)
    {
        _clients  = clients;
        _packages = packages;
        _rules    = rules;
        _fields   = fields;
    }

    // ── Clients list ────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Index(string? search, bool showInactive = false)
    {
        var clients = showInactive
            ? await _clients.GetAllClientsAsync()
            : await _clients.GetActiveClientsAsync();

        if (!string.IsNullOrWhiteSpace(search))
            clients = clients.Where(c =>
                c.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

        return View(new ClientsListViewModel
        {
            Clients      = clients.Select(ToClientRow).ToList(),
            SearchQuery  = search,
            ShowInactive = showInactive,
        });
    }

    // ── Add Client ───────────────────────────────────────────────────────────

    [HttpGet]
    public IActionResult Add() => View(new AddClientViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(AddClientViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var clientId = await _clients.AddClientAsync(new Client { Name = vm.Name });
        var pkgId    = await _packages.AddPackageAsync(new ClientPackage
        {
            ClientId         = clientId,
            PackageName      = vm.PackageName,
            SftpInboundPath  = vm.SftpInboundPath,
            SftpOutboundPath = vm.SftpOutboundPath,
            IsDefault        = true,
            IsActive         = true,
        });
        await _rules.SeedDefaultRulesAsync(pkgId);

        TempData["Success"] = $"Client \"{vm.Name}\" created.";
        return RedirectToAction(nameof(Index));
    }

    // ── Edit Client ──────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _clients.GetClientAsync(id);
        if (c is null) return NotFound();
        return View(new EditClientViewModel { ClientId = c.ClientId, Name = c.Name, IsActive = c.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditClientViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        await _clients.UpdateClientAsync(new Client { ClientId = vm.ClientId, Name = vm.Name, IsActive = vm.IsActive });
        TempData["Success"] = "Client updated.";
        return RedirectToAction(nameof(Index));
    }

    // ── Packages split-panel ─────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Packages(int clientId, int? pkg)
    {
        var client = await _clients.GetClientAsync(clientId);
        if (client is null) return NotFound();

        var pkgs        = await _packages.GetPackagesAsync(clientId);
        var packageRows = pkgs.Select(ToPackageRow).ToList();

        var selectedId = pkg
            ?? packageRows.FirstOrDefault(p => p.IsDefault)?.ClientPackageId
            ?? packageRows.FirstOrDefault()?.ClientPackageId;

        var vm = new ClientPackagesViewModel
        {
            ClientId          = client.ClientId,
            ClientName        = client.Name,
            Packages          = packageRows,
            SelectedPackageId = selectedId,
        };

        if (selectedId.HasValue)
        {
            var selRow = packageRows.FirstOrDefault(p => p.ClientPackageId == selectedId.Value);
            vm.SelectedConfig = new PackageConfigDetailViewModel
            {
                ClientId        = clientId,
                ClientName      = client.Name,
                PackageName     = selRow?.PackageName ?? string.Empty,
                Version         = "1.0",
                NotifyOnSuccess = true,
                NotifyOnError   = true,
                NotifyEmails    = new List<string>(),
            };

            var ruleEntities = await _rules.GetRulesAsync(selectedId.Value);
            vm.SelectedRules = ruleEntities.Select(r => new ValidationRuleRow
            {
                RuleId        = r.RuleId,
                RuleName      = r.RuleName,
                Description   = r.Description,
                RuleKey       = r.RuleKey,
                RuleType      = r.RuleType,
                RuleConfig    = r.RuleConfig,
                ConfigSummary = BuildConfigSummary(r.RuleType, r.RuleConfig),
                IsActive      = r.IsActive,
                SortOrder     = r.SortOrder,
            }).ToList();

            var fieldEntities = await _fields.GetFieldsAsync(selectedId.Value);
            vm.SourceFields = fieldEntities.Select(f => new SourceFieldDto
            {
                FieldId       = f.FieldId,
                FieldName     = f.FieldName,
                DataType      = f.DataType,
                IsRequired    = f.IsRequired,
                MaxLength     = f.MaxLength,
                FormatPattern = f.FormatPattern,
                SortOrder     = f.SortOrder,
            }).ToList();
        }

        return View(vm);
    }

    // ── Package config save ──────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SavePackageConfig(int clientId, int clientPackageId)
    {
        TempData["Success"] = "Package configuration saved.";
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    // ── Add Package ──────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> AddPackage(int clientId)
    {
        var c = await _clients.GetClientAsync(clientId);
        if (c is null) return NotFound();
        return View(new AddPackageViewModel { ClientId = clientId, ClientName = c.Name });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPackage(AddPackageViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var pkgId = await _packages.AddPackageAsync(new ClientPackage
        {
            ClientId         = vm.ClientId,
            PackageName      = vm.PackageName,
            SftpInboundPath  = vm.SftpInboundPath,
            SftpOutboundPath = vm.SftpOutboundPath,
            IsDefault        = vm.IsDefault,
            IsActive         = true,
        });

        if (vm.IsDefault)
            await _packages.SetDefaultAsync(vm.ClientId, pkgId);

        await _rules.SeedDefaultRulesAsync(pkgId);

        TempData["Success"] = $"Package \"{vm.PackageName}\" added.";
        return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = pkgId });
    }

    // ── Edit Package ─────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> EditPackage(int clientPackageId, int clientId)
    {
        var pkg = await _packages.GetPackageAsync(clientPackageId);
        if (pkg is null) return NotFound();
        return View(new EditPackageViewModel
        {
            ClientPackageId  = pkg.ClientPackageId,
            ClientId         = pkg.ClientId,
            ClientName       = pkg.ClientName,
            PackageName      = pkg.PackageName,
            SftpInboundPath  = pkg.SftpInboundPath,
            SftpOutboundPath = pkg.SftpOutboundPath,
            IsActive         = pkg.IsActive,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPackage(EditPackageViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        await _packages.UpdatePackageAsync(new ClientPackage
        {
            ClientPackageId  = vm.ClientPackageId,
            ClientId         = vm.ClientId,
            PackageName      = vm.PackageName,
            SftpInboundPath  = vm.SftpInboundPath,
            SftpOutboundPath = vm.SftpOutboundPath,
            IsActive         = vm.IsActive,
        });
        TempData["Success"] = "Package updated.";
        return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
    }

    // ── Set default / Toggle package ─────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefaultPackage(int clientId, int clientPackageId)
    {
        await _packages.SetDefaultAsync(clientId, clientPackageId);
        TempData["Success"] = "Default package updated.";
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePackageActive(int clientId, int clientPackageId, bool activate)
    {
        await _packages.SetActiveAsync(clientPackageId, activate);
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    // ── Validation Rules CRUD ────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddValidationRule(AddValidationRuleViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Could not add rule — please check the form.";
            return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
        }

        await _rules.AddRuleAsync(new ValidationRule
        {
            ClientPackageId = vm.ClientPackageId,
            RuleName        = vm.RuleName,
            Description     = vm.Description,
            RuleKey         = vm.RuleName.ToLowerInvariant().Replace(" ", "_"),
            RuleType        = vm.RuleType,
            RuleConfig      = SerializeRuleConfig(
                vm.RuleType, vm.TargetField, vm.Pattern, vm.Expression,
                vm.Tolerance, vm.DateFormat, vm.MinValue, vm.MaxValue,
                vm.ConditionField, vm.ConditionValue, vm.AllowedValues, vm.CustomMessage),
            IsActive        = true,
        });

        TempData["Success"] = $"Rule \"{vm.RuleName}\" added.";
        return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditValidationRule(EditValidationRuleViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Could not update rule — please check the form.";
            return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
        }

        var existing = await _rules.GetRuleAsync(vm.RuleId);
        if (existing is null) return NotFound();

        existing.RuleName    = vm.RuleName;
        existing.Description = vm.Description;
        existing.RuleType    = vm.RuleType;
        existing.RuleConfig  = SerializeRuleConfig(
            vm.RuleType, vm.TargetField, vm.Pattern, vm.Expression,
            vm.Tolerance, vm.DateFormat, vm.MinValue, vm.MaxValue,
            vm.ConditionField, vm.ConditionValue, vm.AllowedValues, vm.CustomMessage);

        await _rules.UpdateRuleAsync(existing);

        TempData["Success"] = "Rule updated.";
        return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleValidationRule(int clientId, int clientPackageId, int ruleId, bool activate)
    {
        await _rules.SetActiveAsync(ruleId, activate);
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteValidationRule(int clientId, int clientPackageId, int ruleId)
    {
        await _rules.DeleteRuleAsync(ruleId);
        TempData["Success"] = "Rule deleted.";
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    // ── Source Fields CRUD ───────────────────────────────────────────────────

    /// <summary>Save a single source field (add or update).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSourceField(
        int     clientId,
        int     clientPackageId,
        int     fieldId,
        string  fieldName,
        string  dataType      = "String",
        bool    isRequired    = false,
        int?    maxLength     = null,
        string? formatPattern = null,
        int     sortOrder     = 0)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            TempData["Error"] = "Field name is required.";
            return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
        }

        await _fields.SaveFieldAsync(new SourceField
        {
            FieldId         = fieldId,
            ClientPackageId = clientPackageId,
            FieldName       = fieldName.Trim(),
            DataType        = dataType,
            IsRequired      = isRequired,
            MaxLength       = maxLength,
            FormatPattern   = string.IsNullOrWhiteSpace(formatPattern) ? null : formatPattern.Trim(),
            SortOrder       = sortOrder,
        });

        TempData["Success"] = fieldId == 0
            ? $"Field \"{fieldName}\" added."
            : $"Field \"{fieldName}\" updated.";

        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    /// <summary>Save the entire source-fields table in one go (inline-edit Save All).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAllSourceFields(SaveAllSourceFieldsViewModel vm)
    {
        // Delete all existing fields for this package, then re-insert every row.
        // A simpler approach: upsert each row individually.
        int sortOrder = 10;
        foreach (var row in vm.Rows.Where(r => !string.IsNullOrWhiteSpace(r.FieldName)))
        {
            row.SortOrder = sortOrder;
            await _fields.SaveFieldAsync(new SourceField
            {
                FieldId         = row.FieldId,
                ClientPackageId = vm.ClientPackageId,
                FieldName       = row.FieldName.Trim(),
                DataType        = string.IsNullOrWhiteSpace(row.DataType) ? "String" : row.DataType,
                IsRequired      = row.IsRequired,
                MaxLength       = row.MaxLength,
                FormatPattern   = string.IsNullOrWhiteSpace(row.FormatPattern) ? null : row.FormatPattern.Trim(),
                SortOrder       = sortOrder,
            });
            sortOrder += 10;
        }

        TempData["Success"] = "Source fields saved.";
        return RedirectToAction(nameof(Packages), new { clientId = vm.ClientId, pkg = vm.ClientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSourceField(int clientId, int clientPackageId, int fieldId)
    {
        await _fields.DeleteFieldAsync(fieldId);
        TempData["Success"] = "Field deleted.";
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportSourceFields(int clientId, int clientPackageId, List<string> fieldNames)
    {
        var names = fieldNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count == 0)
        {
            TempData["Error"] = "No fields selected to import.";
            return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
        }

        await _fields.BulkInsertAsync(clientPackageId, names);
        TempData["Success"] = $"{names.Count} field(s) imported.";
        return RedirectToAction(nameof(Packages), new { clientId, pkg = clientPackageId });
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Serialises flat VM config fields into the JSON RuleConfig blob.</summary>
    private static string SerializeRuleConfig(
        string  ruleType,
        string? targetField,
        string? pattern,
        string? expression,
        string? tolerance,
        string? dateFormat,
        string? minValue,
        string? maxValue,
        string? conditionField,
        string? conditionValue,
        string? allowedValues,
        string? customMessage)
    {
        var d = new Dictionary<string, string>();

        switch (ruleType)
        {
            case "required":
                Set(d, "field",   targetField);
                Set(d, "message", customMessage);
                break;

            case "no_duplicate":
                Set(d, "field",   targetField);
                Set(d, "message", customMessage);
                break;

            case "regex":
                Set(d, "field",   targetField);
                Set(d, "pattern", pattern);
                Set(d, "message", customMessage);
                break;

            case "formula":
                Set(d, "fields",      targetField);
                Set(d, "expression",  expression);
                Set(d, "tolerance",   tolerance);
                Set(d, "message",     customMessage);
                break;

            case "range":
                Set(d, "field",   targetField);
                Set(d, "min",     minValue);
                Set(d, "max",     maxValue);
                Set(d, "message", customMessage);
                break;

            case "date_format":
                Set(d, "field",   targetField);
                Set(d, "format",  dateFormat);
                Set(d, "message", customMessage);
                break;

            case "conditional_required":
                Set(d, "field",           targetField);
                Set(d, "conditionField",  conditionField);
                Set(d, "conditionValue",  conditionValue);
                Set(d, "message",         customMessage);
                break;

            case "allowed_values":
                Set(d, "field",         targetField);
                Set(d, "allowedValues", allowedValues);
                Set(d, "message",       customMessage);
                break;
        }

        return JsonSerializer.Serialize(d);

        static void Set(Dictionary<string, string> dict, string key, string? val)
        {
            if (!string.IsNullOrWhiteSpace(val)) dict[key] = val;
        }
    }

    /// <summary>Builds a one-line human-readable summary from the stored JSON config.</summary>
    private static string BuildConfigSummary(string ruleType, string ruleConfig)
    {
        try
        {
            using var doc  = JsonDocument.Parse(string.IsNullOrWhiteSpace(ruleConfig) ? "{}" : ruleConfig);
            var root = doc.RootElement;
            string Prop(string key) => root.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";

            return ruleType switch
            {
                "required"             => $"Field: {Prop("field")}",
                "no_duplicate"         => $"No duplicates on: {Prop("field")}",
                "regex"                => $"Field: {Prop("field")}  Pattern: {Prop("pattern")}",
                "formula"              => $"Fields: {Prop("fields")}  Expr: {Prop("expression")}",
                "range"                => $"Field: {Prop("field")}  Min: {Prop("min")}  Max: {Prop("max")}",
                "date_format"          => $"Field: {Prop("field")}  Format: {Prop("format")}",
                "conditional_required" => $"Field: {Prop("field")}  When {Prop("conditionField")} = {Prop("conditionValue")}",
                "allowed_values"       => $"Field: {Prop("field")}  Allowed: {Prop("allowedValues")}",
                _                      => string.Empty,
            };
        }
        catch { return string.Empty; }
    }

    private static ClientRow ToClientRow(Client c) => new()
    {
        ClientId                = c.ClientId,
        Name                    = c.Name,
        IsActive                = c.IsActive,
        CreatedAt               = c.CreatedAt,
        DefaultPackageName      = c.DefaultPackageName,
        DefaultSftpInboundPath  = c.DefaultSftpInboundPath,
        DefaultSftpOutboundPath = c.DefaultSftpOutboundPath,
        PackageCount            = c.PackageCount,
    };

    private static PackageRow ToPackageRow(ClientPackage p) => new()
    {
        ClientPackageId  = p.ClientPackageId,
        ClientId         = p.ClientId,
        PackageName      = p.PackageName,
        SftpInboundPath  = p.SftpInboundPath,
        SftpOutboundPath = p.SftpOutboundPath,
        IsDefault        = p.IsDefault,
        IsActive         = p.IsActive,
    };
}
