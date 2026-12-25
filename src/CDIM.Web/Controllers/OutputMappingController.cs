using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.PackageConfigViewAccess)]   // Admin, PackageManager edit; Viewer view only
[CDIM.Web.Filters.ViewOnlyForViewer]
public class OutputMappingController : Controller
{
    private readonly IOutputColumnService  _ocSvc;
    private readonly IClientPackageService _packageService;
    private readonly ISourceFieldService   _fieldService;
    private readonly IValidationRuleService _ruleService;

    public OutputMappingController(
        IOutputColumnService  ocSvc,
        IClientPackageService packageService,
        ISourceFieldService   fieldService,
        IValidationRuleService ruleService)
    {
        _ocSvc          = ocSvc;
        _packageService = packageService;
        _fieldService   = fieldService;
        _ruleService    = ruleService;
    }

    // GET /OutputMapping/Index?clientPackageId=5
    public async Task<IActionResult> Index(int clientPackageId)
    {
        var columns = (await _ocSvc.GetColumnsAsync(clientPackageId)).ToList();
        var pkg     = await _packageService.GetPackageAsync(clientPackageId);
        var rules   = (await _ruleService.GetRulesAsync(clientPackageId)).Where(r => r.IsActive).ToList();

        var vm = new OutputColumnsIndexViewModel
        {
            ClientPackageId = clientPackageId,
            PackageName     = pkg?.PackageName ?? string.Empty,
            ClientName      = pkg?.ClientName  ?? string.Empty,
            Columns         = columns.Select(c => new OutputColumnRowViewModel
            {
                OutputColumnId   = c.OutputColumnId,
                SortOrder        = c.SortOrder,
                OutputColumnName = c.OutputColumnName,
                ColumnType       = c.ColumnType ?? "Text",
                SourceField      = c.SourceField ?? string.Empty,
                Checks           = rules
                    .Where(r => RuleTargets(r, c.OutputColumnName, c.SourceField))
                    .OrderBy(r => r.SortOrder)
                    .Select(r => r.RuleKey)
                    .ToList(),
                ConversionSteps  = StepsFromConfig(c.ConversionConfig),
            }).ToList()
        };

        ViewData["Title"] = "Output Mapping";

        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return PartialView(vm);

        return View(vm);
    }

    // GET /OutputMapping/EditColumn?outputColumnId=0&clientPackageId=5
    public async Task<IActionResult> EditColumn(int outputColumnId, int clientPackageId)
    {
        OutputColumnEditViewModel vm;

        if (outputColumnId > 0)
        {
            var col = await _ocSvc.GetColumnAsync(outputColumnId);
            vm = new OutputColumnEditViewModel
            {
                OutputColumnId   = col?.OutputColumnId   ?? 0,
                ClientPackageId  = col?.ClientPackageId  ?? clientPackageId,
                OutputColumnName = col?.OutputColumnName ?? string.Empty,
                ColumnType       = col?.ColumnType       ?? "Text",
                SourceField      = col?.SourceField      ?? string.Empty,
                SortOrder        = col?.SortOrder        ?? 0,
            };
        }
        else
        {
            var count = await _ocSvc.CountColumnsAsync(clientPackageId);
            vm = new OutputColumnEditViewModel
            {
                OutputColumnId  = 0,
                ClientPackageId = clientPackageId,
                ColumnType      = "Text",
                SortOrder       = count + 1,
            };
        }

        var editFields = await _fieldService.GetFieldsAsync(vm.ClientPackageId);
        vm.SourceFieldOptions = editFields.OrderBy(f => f.SortOrder).Select(f => f.FieldName).ToList();

        return PartialView("_EditColumn", vm);
    }

    // GET /OutputMapping/Mapping?outputColumnId=5
    // Branch / condition / output / conversion-step editor for one output column.
    [HttpGet]
    public async Task<IActionResult> Mapping(int outputColumnId)
    {
        var col = await _ocSvc.GetColumnAsync(outputColumnId);
        if (col is null) return NotFound();

        var fields = await _fieldService.GetFieldsAsync(col.ClientPackageId);

        var vm = new OutputColumnMappingViewModel
        {
            OutputColumnId   = col.OutputColumnId,
            ClientPackageId  = col.ClientPackageId,
            OutputColumnName = col.OutputColumnName,
            ColumnType       = col.ColumnType ?? "Text",
            SourceField      = col.SourceField ?? string.Empty,
            ConfigJson       = string.IsNullOrWhiteSpace(col.ConversionConfig) ? "{}" : col.ConversionConfig,
            SourceColumns    = fields
                .OrderBy(f => f.SortOrder)
                .Select(f => new MappingSourceColumn { Name = f.FieldName, DataType = f.DataType })
                .ToList(),
        };

        return PartialView("_MappingEditor", vm);
    }

    // POST /OutputMapping/SaveMapping
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMapping(int outputColumnId, string configJson)
    {
        if (string.IsNullOrWhiteSpace(configJson) || configJson.Length > 200_000)
            return BadRequest(new { success = false, message = "Invalid mapping." });

        try
        {
            using var doc = JsonDocument.Parse(configJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return BadRequest(new { success = false, message = "Invalid mapping." });
        }
        catch (JsonException)
        {
            return BadRequest(new { success = false, message = "Invalid mapping." });
        }

        var col = await _ocSvc.GetColumnAsync(outputColumnId);
        if (col is null) return NotFound();

        col.ConversionConfig = configJson;

        // Source Field is managed from both screens: follow the first branch
        // whose output is a source column.
        var mappedSource = SourceFromConfig(configJson);
        if (!string.IsNullOrEmpty(mappedSource)) col.SourceField = mappedSource;

        await _ocSvc.UpdateColumnAsync(col);

        return Json(new { success = true });
    }

    // POST /OutputMapping/Save
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(OutputColumnEditViewModel model)
    {
        // Keep the mapping saved from the Mapping editor when only the column
        // details (name / type / source) are edited.
        var existing = model.OutputColumnId > 0
            ? await _ocSvc.GetColumnAsync(model.OutputColumnId)
            : null;

        var col = new OutputColumn
        {
            OutputColumnId   = model.OutputColumnId,
            ClientPackageId  = model.ClientPackageId,
            OutputColumnName = model.OutputColumnName,
            ColumnType       = model.ColumnType,
            SourceField      = model.SourceField,
            SortOrder        = model.SortOrder,
            ConversionConfig = existing is null
                ? DefaultConfig(model.SourceField)
                : SyncSourceIntoConfig(existing.ConversionConfig, model.SourceField),
            IsActive         = true,
        };

        if (model.OutputColumnId == 0)
            await _ocSvc.AddColumnAsync(col);
        else
            await _ocSvc.UpdateColumnAsync(col);

        return RedirectToAction(nameof(Index), new { clientPackageId = model.ClientPackageId });
    }

    // POST /OutputMapping/Delete
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int outputColumnId, int clientPackageId)
    {
        await _ocSvc.DeleteColumnAsync(outputColumnId);
        return Json(new { success = true });
    }

    // ── Source Field <-> mapping sync helpers ─────────────────────────────
    private static string StripSrc(string? v)
    {
        v = (v ?? string.Empty).Trim();
        return v.StartsWith("{src.") && v.EndsWith("}") ? v[5..^1] : v;
    }

    private static JsonObject? FirstColumnOut(JsonNode? root)
    {
        if (root?["branches"] is not JsonArray arr) return null;
        foreach (var b in arr)
            if (b?["out"] is JsonObject o && (string?)o["kind"] == "column") return o;
        return null;
    }

    private static string? SourceFromConfig(string? json)
    {
        try
        {
            var name = (string?)FirstColumnOut(JsonNode.Parse(json ?? "{}"))?["value"];
            return string.IsNullOrWhiteSpace(name) ? null : "{src." + name + "}";
        }
        catch (JsonException) { return null; }
    }

    private static string SyncSourceIntoConfig(string? json, string? sourceField)
    {
        if (string.IsNullOrWhiteSpace(json)) return "{}";
        try
        {
            var root = JsonNode.Parse(json);
            var name = StripSrc(sourceField);
            var o = FirstColumnOut(root);
            if (o is null || name.Length == 0) return json;
            o["value"] = name;
            return root!.ToJsonString();
        }
        catch (JsonException) { return json; }
    }

    // ── Grid helpers: Checks + Conversion Steps come from the database ────
    private static bool RuleTargets(ValidationRule r, string columnName, string? sourceField)
    {
        static string N(string? s) => (s ?? string.Empty).Trim().ToLowerInvariant();
        var src = N(sourceField);
        if (src.StartsWith("{src.") && src.EndsWith("}")) src = src[5..^1];

        if (N(r.AttachedTo) == N(columnName)) return true;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(r.RuleConfig) ? "{}" : r.RuleConfig);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("field", out var f) && f.ValueKind == JsonValueKind.String)
            {
                var fld = N(f.GetString());
                return fld.Length > 0 && (fld == N(columnName) || fld == src);
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static List<string> StepsFromConfig(string? json)
    {
        var steps = new List<string>();
        try
        {
            var root = JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            void Collect(JsonNode? holder)
            {
                if (holder?["steps"] is not JsonArray s) return;
                foreach (var x in s)
                {
                    var label = (string?)x;
                    if (!string.IsNullOrWhiteSpace(label) && !steps.Contains(label)) steps.Add(label);
                }
            }
            if (root?["branches"] is JsonArray arr)
                foreach (var b in arr) Collect(b);
            // "Always" / Else card: runs when no branch matches (or when there are no branches)
            Collect(root?["else"]);
        }
        catch (JsonException) { }
        return steps;
    }

    // ── Lookup tables ─────────────────────────────────────────────────────
    // GET /OutputMapping/LookupTableList?clientPackageId=5
    [HttpGet]
    public async Task<IActionResult> LookupTableList(int clientPackageId)
    {
        var tables = await _ocSvc.GetLookupTablesAsync(clientPackageId);
        return Json(tables.Select(t => new { id = t.LookupTableId, name = t.TableName, count = t.ValueCount }));
    }

    // GET /OutputMapping/LookupTableData?clientPackageId=5&lookupTableId=2
    [HttpGet]
    public async Task<IActionResult> LookupTableData(int clientPackageId, int lookupTableId)
    {
        var t = await _ocSvc.GetLookupTableAsync(clientPackageId, lookupTableId);
        if (t is null) return NotFound();
        return Json(new
        {
            id     = t.LookupTableId,
            name   = t.TableName,
            values = t.Values.Select(v => new { f = v.FileValue, o = v.OutputValue })
        });
    }

    // POST /OutputMapping/SaveLookupTable   (valuesJson = [{"f":"..","o":".."}])
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLookupTable(int lookupTableId, int clientPackageId, string tableName, string valuesJson)
    {
        tableName = (tableName ?? string.Empty).Trim();
        if (tableName.Length == 0 || tableName.Length > 100)
            return BadRequest(new { success = false, message = "Enter a table name (up to 100 characters)." });

        List<LookupTableValue> values;
        try
        {
            var rows = JsonSerializer.Deserialize<List<LookupRowDto>>(valuesJson ?? "[]") ?? new();
            if (rows.Count > 50_000)
                return BadRequest(new { success = false, message = "A lookup table can hold up to 50,000 values." });

            values = new List<LookupTableValue>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                var f = (r.f ?? string.Empty).Trim();
                var o = (r.o ?? string.Empty).Trim();
                if (f.Length == 0 && o.Length == 0) continue;          // ignore empty rows
                if (f.Length == 0)
                    return BadRequest(new { success = false, message = "Every row needs a value in the file." });
                if (f.Length > 500 || o.Length > 500)
                    return BadRequest(new { success = false, message = "Values can be up to 500 characters." });
                if (!seen.Add(f))
                    return BadRequest(new { success = false, message = "Duplicate value in file: " + f });
                values.Add(new LookupTableValue { FileValue = f, OutputValue = o });
            }
        }
        catch (JsonException)
        {
            return BadRequest(new { success = false, message = "Invalid table data." });
        }

        try
        {
            var existing = (await _ocSvc.GetLookupTablesAsync(clientPackageId)).ToList();
            if (existing.Any(x => x.LookupTableId != lookupTableId &&
                                  string.Equals(x.TableName, tableName, StringComparison.OrdinalIgnoreCase)))
                return BadRequest(new { success = false, message = "A table with this name already exists." });

            if (lookupTableId > 0 && existing.All(x => x.LookupTableId != lookupTableId))
                return NotFound();

            var id = await _ocSvc.SaveLookupTableAsync(new LookupTable
            {
                LookupTableId   = lookupTableId,
                ClientPackageId = clientPackageId,
                TableName       = tableName,
                Values          = values,
            });

            return Json(new { success = true, id, name = tableName, count = values.Count });
        }
        catch (Exception)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Could not save the table. Make sure the database script 008_LookupTables.sql has been run."
            });
        }
    }

    private sealed class LookupRowDto
    {
        public string? f { get; set; }
        public string? o { get; set; }
    }

    // Every column starts with Branch 1 (no conditions, writes the source column) and a blank Else.
    private static string DefaultConfig(string? sourceField)
    {
        var name = StripSrc(sourceField);
        var branchOut = name.Length > 0
            ? new JsonObject { ["kind"] = "column", ["value"] = name }
            : new JsonObject { ["kind"] = "blank", ["value"] = "" };
        return new JsonObject
        {
            ["version"]  = 2,
            ["branches"] = new JsonArray(new JsonObject
            {
                ["match"] = "ALL",
                ["when"]  = new JsonArray(),
                ["out"]   = branchOut,
                ["steps"] = new JsonArray()
            }),
            ["else"]     = new JsonObject
            {
                ["out"]   = new JsonObject { ["kind"] = "blank", ["value"] = "" },
                ["steps"] = new JsonArray()
            }
        }.ToJsonString();
    }
}
