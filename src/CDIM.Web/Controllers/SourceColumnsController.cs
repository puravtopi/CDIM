using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.PackageConfigViewAccess)]   // Admin, PackageManager edit; Viewer view only
[CDIM.Web.Filters.ViewOnlyForViewer]
public class SourceColumnsController : Controller
{
    private readonly ISourceFieldService   _fieldService;
    private readonly IClientPackageService _packageService;
    private readonly IOutputColumnService  _ocSvc;
    private readonly IValidationRuleService _ruleSvc;
    private readonly ISftpTestService       _sftp;

    public SourceColumnsController(
        ISourceFieldService   fieldService,
        IClientPackageService packageService,
        IOutputColumnService  ocSvc,
        IValidationRuleService ruleSvc,
        ISftpTestService       sftp)
    {
        _fieldService   = fieldService;
        _packageService = packageService;
        _ocSvc          = ocSvc;
        _ruleSvc        = ruleSvc;
        _sftp           = sftp;
    }

    // GET /SourceColumns/Index?clientPackageId=5
    // When called via AJAX (X-Requested-With: XMLHttpRequest) returns partial (no layout)
    // so it can be embedded inside the PackageConfig tab panel.
    public async Task<IActionResult> Index(int clientPackageId)
    {
        var fields  = await _fieldService.GetFieldsAsync(clientPackageId);
        var pkg     = await _packageService.GetPackageAsync(clientPackageId);

        var vm = new SourceColumnsIndexViewModel
        {
            ClientPackageId = clientPackageId,
            PackageName     = pkg?.PackageName ?? string.Empty,
            ClientName      = pkg?.ClientName  ?? string.Empty,
            Fields          = fields.Select((f, i) => new SourceFieldRowViewModel
            {
                FieldId       = f.FieldId,
                SortOrder     = f.SortOrder,
                FieldName     = f.FieldName,
                VariableName  = $"{{src.{f.FieldName}}}",
                DataType      = f.DataType,
                IsRequired    = f.IsRequired,
                MaxLength     = f.MaxLength,
                FormatPattern = f.FormatPattern,
            }).ToList()
        };

        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return PartialView(vm);

        return View(vm);
    }

    // POST /SourceColumns/Save
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(SourceFieldEditViewModel vm)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        // remember the current name so a rename can be carried into rules / output mapping
        string? oldName = null;
        if (vm.FieldId > 0)
            oldName = (await _fieldService.GetFieldsAsync(vm.ClientPackageId))
                        .FirstOrDefault(f => f.FieldId == vm.FieldId)?.FieldName;

        var field = new SourceField
        {
            FieldId         = vm.FieldId,
            ClientPackageId = vm.ClientPackageId,
            FieldName       = vm.FieldName.Trim(),
            DataType        = vm.DataType,
            IsRequired      = vm.IsRequired,
            MaxLength       = vm.MaxLength,
            FormatPattern   = string.IsNullOrWhiteSpace(vm.FormatPattern) ? null : vm.FormatPattern.Trim(),
            SortOrder       = vm.SortOrder,
        };

        await _fieldService.SaveFieldAsync(field);

        if (!string.IsNullOrEmpty(oldName) && !string.Equals(oldName, field.FieldName, StringComparison.Ordinal))
            await CascadeRenameAsync(vm.ClientPackageId, oldName, field.FieldName);
        return RedirectToAction(nameof(Index), new { clientPackageId = vm.ClientPackageId });
    }

    // ── Rename a source column everywhere it is referenced ───────────────────
    private static string Bare(string? v)
    {
        v = (v ?? string.Empty).Trim();
        return v.StartsWith("{src.") && v.EndsWith("}") ? v[5..^1] : v;
    }
    private static bool Same(string? a, string b) =>
        string.Equals(Bare(a), b, StringComparison.OrdinalIgnoreCase);
    private static string Renamed(string current, string newName) =>
        current.TrimStart().StartsWith("{src.") ? "{src." + newName + "}" : newName;

    /// <summary>Returns the updated JSON, or null when nothing referenced the old name.</summary>
    private static string? RenameInConfig(string? json, string oldName, string newName)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        System.Text.Json.Nodes.JsonNode? root;
        try { root = System.Text.Json.Nodes.JsonNode.Parse(json); }
        catch (System.Text.Json.JsonException) { return null; }

        bool changed = false;
        void Walk(System.Text.Json.Nodes.JsonNode? n)
        {
            if (n is System.Text.Json.Nodes.JsonObject o)
            {
                foreach (var key in new[] { "column", "field" })
                    if (o[key] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var s) && Same(s, oldName))
                    { o[key] = Renamed(s, newName); changed = true; }

                // value that points at a source column: { kind|valueType: "column", value: "<name>" }
                var kind = (o["kind"] ?? o["valueType"])?.ToString();
                if (string.Equals(kind, "column", StringComparison.OrdinalIgnoreCase)
                    && o["value"] is System.Text.Json.Nodes.JsonValue vv && vv.TryGetValue<string>(out var sv) && Same(sv, oldName))
                { o["value"] = Renamed(sv, newName); changed = true; }

                foreach (var child in o.Select(kv => kv.Value).ToList()) Walk(child);
            }
            else if (n is System.Text.Json.Nodes.JsonArray a)
            {
                foreach (var child in a) Walk(child);
            }
        }
        Walk(root);
        return changed ? root!.ToJsonString() : null;
    }

    private async Task CascadeRenameAsync(int clientPackageId, string oldName, string newName)
    {
        try
        {
            foreach (var oc in (await _ocSvc.GetColumnsAsync(clientPackageId)).ToList())
            {
                bool changed = false;
                if (Same(oc.SourceField, oldName)) { oc.SourceField = Renamed(oc.SourceField ?? "", newName); changed = true; }
                var cfg = RenameInConfig(oc.ConversionConfig, oldName, newName);
                if (cfg != null) { oc.ConversionConfig = cfg; changed = true; }
                if (changed) await _ocSvc.UpdateColumnAsync(oc);
            }

            foreach (var r in (await _ruleSvc.GetRulesAsync(clientPackageId)).ToList())
            {
                bool changed = false;
                if (Same(r.AttachedTo, oldName)) { r.AttachedTo = newName; changed = true; }
                var cfg = RenameInConfig(r.RuleConfig, oldName, newName);
                if (cfg != null) { r.RuleConfig = cfg; changed = true; }
                if (changed) await _ruleSvc.UpdateRuleAsync(r);
            }
        }
        catch (Exception)
        {
            // the column itself is already saved; a failed cascade must not break the request
        }
    }

    // ── Read header of the sample file → list columns with duplicate check ───
    // POST /SourceColumns/ReadHeader
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReadHeader(
        int clientPackageId, string host, int port, string username, string authType,
        string? password, string? privateKey, string? passphrase,
        string? filePath, string? fileType, string? delimiter, string? sheetName)
    {
        var result = await _sftp.ReadHeaderAsync(new SftpTestRequest
        {
            ClientPackageId = clientPackageId,
            Host = host ?? string.Empty, Port = port, Username = username ?? string.Empty,
            AuthType = authType ?? "Password", Password = password, PrivateKey = privateKey, Passphrase = passphrase
        }, filePath ?? string.Empty, fileType, delimiter, sheetName);

        if (!result.Success)
            return Json(new { success = false, message = result.Message });

        var existing = new HashSet<string>(
            (await _fieldService.GetFieldsAsync(clientPackageId)).Select(f => (f.FieldName ?? "").Trim()),
            StringComparer.OrdinalIgnoreCase);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = result.Columns.Select(name =>
        {
            var n = name.Trim();
            string status = existing.Contains(n) ? "exists"
                          : !seen.Add(n)         ? "dupinfile"
                          : "new";
            if (status == "exists") seen.Add(n);
            return new { name = n, status, tooLong = n.Length > 100 };
        }).ToList();

        return Json(new { success = true, message = result.Message, columns });
    }

    // POST /SourceColumns/ImportColumns  - adds only the names that are not already source columns
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportColumns(int clientPackageId, string[]? names)
    {
        var current = (await _fieldService.GetFieldsAsync(clientPackageId)).ToList();
        var known   = new HashSet<string>(current.Select(f => (f.FieldName ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
        int sort    = current.Count == 0 ? 1 : current.Max(f => f.SortOrder) + 1;

        var added = new List<string>();
        var skipped = new List<string>();
        foreach (var raw in names ?? Array.Empty<string>())
        {
            var n = (raw ?? string.Empty).Trim();
            if (n.Length == 0) continue;
            if (n.Length > 100 || !known.Add(n)) { skipped.Add(n); continue; }

            await _fieldService.SaveFieldAsync(new SourceField
            {
                FieldId         = 0,
                ClientPackageId = clientPackageId,
                FieldName       = n,
                DataType        = "String",
                IsRequired      = false,
                SortOrder       = sort++,
            });
            added.Add(n);
        }

        return Json(new { success = true, added = added.Count, skipped });
    }

    // POST /SourceColumns/Delete
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int fieldId, int clientPackageId)
    {
        await _fieldService.DeleteFieldAsync(fieldId);

        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return Json(new { success = true });

        return RedirectToAction(nameof(Index), new { clientPackageId });
    }

    // GET /SourceColumns/EditField?fieldId=3&clientPackageId=5  (partial panel via AJAX)
    // fieldId=0 means "new field" — returns a blank form
    public async Task<IActionResult> EditField(int fieldId, int clientPackageId)
    {
        if (fieldId == 0)
        {
            var allFields = await _fieldService.GetFieldsAsync(clientPackageId);
            var nextSort  = allFields.Count() + 1;
            var blank = new SourceFieldEditViewModel
            {
                FieldId         = 0,
                ClientPackageId = clientPackageId,
                DataType        = "String",
                SortOrder       = nextSort,
            };
            return PartialView("_EditField", blank);
        }

        var fields = await _fieldService.GetFieldsAsync(clientPackageId);
        var field  = fields.FirstOrDefault(f => f.FieldId == fieldId);
        if (field == null) return NotFound();

        var vm = new SourceFieldEditViewModel
        {
            FieldId         = field.FieldId,
            ClientPackageId = field.ClientPackageId,
            FieldName       = field.FieldName,
            DataType        = field.DataType,
            IsRequired      = field.IsRequired,
            MaxLength       = field.MaxLength,
            FormatPattern   = field.FormatPattern,
            SortOrder       = field.SortOrder,
        };
        return PartialView("_EditField", vm);
    }
}
