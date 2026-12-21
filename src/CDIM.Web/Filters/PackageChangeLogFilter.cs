using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using CDIM.Core.Interfaces.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CDIM.Web.Filters;

/// <summary>
/// Records a Change History entry whenever a package's source columns, validation rules,
/// output columns / mapping or lookup tables are saved, removed or reordered.
/// Package Settings changes are logged by PackageConfigController.Save itself.
/// </summary>
public class PackageChangeLogFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> Tracked = new(StringComparer.OrdinalIgnoreCase)
    {
        "PackageConfig/SaveOutputColumn", "PackageConfig/DeleteOutputColumn", "PackageConfig/ReorderOutputColumns",
        "OutputMapping/SaveMapping", "OutputMapping/Save", "OutputMapping/Delete", "OutputMapping/SaveLookupTable",
        "SourceColumns/Save", "SourceColumns/Delete",
        "ValidationRules/Save", "ValidationRules/SetActive", "ValidationRules/Delete",
    };

    private readonly IPackageHistoryService _history;
    private readonly IOutputColumnService   _oc;
    private readonly ISourceFieldService    _fields;
    private readonly IValidationRuleService _rules;

    public PackageChangeLogFilter(
        IPackageHistoryService history, IOutputColumnService oc,
        ISourceFieldService fields, IValidationRuleService rules)
    {
        _history = history; _oc = oc; _fields = fields; _rules = rules;
    }

    private sealed class Pre
    {
        public int     PackageId;
        public object? Old;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
    {
        if (!HttpMethods.IsPost(ctx.HttpContext.Request.Method)) { await next(); return; }

        var key = $"{ctx.RouteData.Values["controller"]}/{ctx.RouteData.Values["action"]}";
        if (!Tracked.Contains(key)) { await next(); return; }

        Pre? pre = null;
        try { pre = await CaptureAsync(key, ctx.ActionArguments); } catch { /* ignore */ }

        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled) return;
        if (!Succeeded(executed.Result)) return;

        try
        {
            var (summary, details) = Describe(key, ctx.ActionArguments, pre);
            if (summary == null) return;

            int pkg = pre?.PackageId > 0 ? pre.PackageId : ToInt(Arg(ctx.ActionArguments, "clientPackageId"));
            await _history.LogAsync(pkg, ctx.HttpContext.User.Identity?.Name ?? "System", summary, details);
        }
        catch { /* never break the request */ }
    }

    // ── state before the action runs (needed for deletes and for before/after diffs) ──
    private async Task<Pre> CaptureAsync(string key, IDictionary<string, object?> a)
    {
        var pre = new Pre { PackageId = ToInt(Arg(a, "clientPackageId")) };
        var k = key.ToLowerInvariant();

        if (k is "packageconfig/deleteoutputcolumn" or "outputmapping/savemapping"
              or "outputmapping/delete" or "packageconfig/saveoutputcolumn")
        {
            int id = ToInt(Arg(a, "outputColumnId"));
            if (id > 0)
            {
                var col = await _oc.GetColumnAsync(id);
                pre.Old = col;
                if (col != null && pre.PackageId <= 0) pre.PackageId = col.ClientPackageId;
            }
        }
        else if (k == "outputmapping/save")
        {
            var m = Arg(a, "model");
            int id = ToInt(Prop(m, "OutputColumnId"));
            pre.PackageId = ToInt(Prop(m, "ClientPackageId"));
            if (id > 0) pre.Old = await _oc.GetColumnAsync(id);
        }
        else if (k.StartsWith("sourcecolumns/"))
        {
            var m = Arg(a, "vm");
            int id = k.EndsWith("save") ? ToInt(Prop(m, "FieldId")) : ToInt(Arg(a, "fieldId"));
            if (k.EndsWith("save")) pre.PackageId = ToInt(Prop(m, "ClientPackageId"));
            if (id > 0)
                pre.Old = (await _fields.GetFieldsAsync(pre.PackageId)).FirstOrDefault(f => f.FieldId == id);
        }
        else if (k.StartsWith("validationrules/"))
        {
            var m = Arg(a, "vm");
            int id = k.EndsWith("save") ? ToInt(Prop(m, "RuleId")) : ToInt(Arg(a, "ruleId"));
            if (k.EndsWith("save")) pre.PackageId = ToInt(Prop(m, "ClientPackageId"));
            if (id > 0)
                pre.Old = (await _rules.GetRulesAsync(pre.PackageId)).FirstOrDefault(r => r.RuleId == id);
        }
        return pre;
    }

    // ── human readable summary + detail lines ────────────────────────────────
    private static (string? Summary, string? Details) Describe(string key, IDictionary<string, object?> a, Pre? pre)
    {
        var d = new List<string>();
        string? s = null;

        switch (key.ToLowerInvariant())
        {
            case "packageconfig/saveoutputcolumn":
            {
                var name = Str(Arg(a, "outputColumnName")).Trim();
                bool upd = ToInt(Arg(a, "outputColumnId")) > 0;
                var o = pre?.Old as CDIM.Core.Models.OutputColumn;
                if (upd && o != null)
                {
                    Diff(d, "Name", o.OutputColumnName, name);
                    Diff(d, "Type", o.ColumnType, Str(Arg(a, "columnType")));
                    Diff(d, "Source field", o.SourceField, Str(Arg(a, "sourceField")).Trim());
                    if (d.Count == 0) return (null, null);
                    s = $"Output column updated: {name}";
                }
                else
                {
                    s = $"Output column added: {name}";
                    d.Add($"Type: {Str(Arg(a, "columnType"))}");
                    d.Add($"Source field: {Str(Arg(a, "sourceField")).Trim()}");
                }
                break;
            }
            case "outputmapping/save":
            {
                var m = Arg(a, "model");
                var name = Str(Prop(m, "OutputColumnName")).Trim();
                var o = pre?.Old as CDIM.Core.Models.OutputColumn;
                if (o != null)
                {
                    Diff(d, "Name", o.OutputColumnName, name);
                    Diff(d, "Type", o.ColumnType, Str(Prop(m, "ColumnType")));
                    Diff(d, "Source field", o.SourceField, Str(Prop(m, "SourceField")).Trim());
                    if (d.Count == 0) return (null, null);
                    s = $"Output column updated: {name}";
                }
                else
                {
                    s = $"Output column added: {name}";
                    d.Add($"Type: {Str(Prop(m, "ColumnType"))}");
                    d.Add($"Source field: {Str(Prop(m, "SourceField")).Trim()}");
                }
                break;
            }
            case "packageconfig/deleteoutputcolumn":
            case "outputmapping/delete":
                if (pre?.Old is not CDIM.Core.Models.OutputColumn del) return (null, null);
                s = $"Output column removed: {del.OutputColumnName}";
                break;
            case "packageconfig/reorderoutputcolumns":
                s = "Output columns re-ordered";
                break;
            case "outputmapping/savemapping":
            {
                var o = pre?.Old as CDIM.Core.Models.OutputColumn;
                if (o == null) return (null, null);
                if (string.Equals((o.ConversionConfig ?? "").Trim(), Str(Arg(a, "configJson")).Trim(), StringComparison.Ordinal))
                    return (null, null);
                s = $"Output mapping updated for column: {o.OutputColumnName}";
                d.Add("Branches, conditions or conversion steps were changed.");
                break;
            }
            case "outputmapping/savelookuptable":
            {
                var name = Str(Arg(a, "tableName")).Trim();
                s = ToInt(Arg(a, "lookupTableId")) > 0 ? $"Lookup table updated: {name}" : $"Lookup table added: {name}";
                break;
            }
            case "sourcecolumns/save":
            {
                var m = Arg(a, "vm");
                var name = Str(Prop(m, "FieldName")).Trim();
                var o = pre?.Old as CDIM.Core.Models.SourceField;
                if (o != null)
                {
                    Diff(d, "Name", o.FieldName, name);
                    Diff(d, "Data type", o.DataType, Str(Prop(m, "DataType")));
                    Diff(d, "Required", o.IsRequired ? "Yes" : "No", Bool(Prop(m, "IsRequired")) ? "Yes" : "No");
                    Diff(d, "Max length", Str(o.MaxLength), Str(Prop(m, "MaxLength")));
                    Diff(d, "Format", o.FormatPattern, Str(Prop(m, "FormatPattern")).Trim());
                    if (d.Count == 0) return (null, null);
                    s = $"Source column updated: {name}";
                }
                else
                {
                    s = $"Source column added: {name}";
                    d.Add($"Data type: {Str(Prop(m, "DataType"))}");
                    d.Add($"Required: {(Bool(Prop(m, "IsRequired")) ? "Yes" : "No")}");
                }
                break;
            }
            case "sourcecolumns/delete":
                s = pre?.Old is CDIM.Core.Models.SourceField sf ? $"Source column removed: {sf.FieldName}" : "Source column removed";
                break;
            case "validationrules/save":
            {
                var m = Arg(a, "vm");
                var label = FirstNonEmpty(Str(Prop(m, "RuleKey")), Str(Prop(m, "RuleName")));
                var o = pre?.Old as CDIM.Core.Models.ValidationRule;
                if (o != null)
                {
                    Diff(d, "Rule name", o.RuleName, Str(Prop(m, "RuleName")));
                    Diff(d, "Severity", o.Severity, Str(Prop(m, "Severity")));
                    Diff(d, "Condition mode", o.ConditionMode, Str(Prop(m, "ConditionMode")));
                    Diff(d, "Active", o.IsActive ? "Yes" : "No", Bool(Prop(m, "IsActive")) ? "Yes" : "No");
                    Diff(d, "Report message", o.ReportMessage, Str(Prop(m, "ReportMessage")));
                    if (d.Count == 0) d.Add("Rule conditions or description were edited.");
                    s = $"Validation rule updated: {label}";
                }
                else
                {
                    s = $"Validation rule added: {label}";
                    d.Add($"Severity: {Str(Prop(m, "Severity"))}");
                    d.Add($"Condition mode: {Str(Prop(m, "ConditionMode"))}");
                }
                break;
            }
            case "validationrules/setactive":
            {
                var o = pre?.Old as CDIM.Core.Models.ValidationRule;
                var label = o == null ? "" : FirstNonEmpty(o.RuleKey, o.RuleName);
                s = $"Validation rule {(Bool(Arg(a, "active")) ? "activated" : "deactivated")}: {label}".TrimEnd(' ', ':');
                break;
            }
            case "validationrules/delete":
            {
                var o = pre?.Old as CDIM.Core.Models.ValidationRule;
                s = o == null ? "Validation rule removed" : $"Validation rule removed: {FirstNonEmpty(o.RuleKey, o.RuleName)}";
                break;
            }
        }
        return (s, d.Count > 0 ? string.Join("\n", d) : null);
    }

    // ── helpers ──────────────────────────────────────────────────────────────
    private static bool Succeeded(IActionResult? r) => r switch
    {
        null => true,
        IStatusCodeActionResult sc when sc.StatusCode is >= 400 => false,
        JsonResult j => j.Value?.GetType().GetProperty("success")?.GetValue(j.Value) is not false,
        _ => true,
    };

    private static object? Arg(IDictionary<string, object?> a, string name) =>
        a.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static object? Prop(object? o, string name) => o?.GetType().GetProperty(name)?.GetValue(o);
    private static string  Str(object? o)  => o?.ToString() ?? string.Empty;
    private static bool    Bool(object? o) => o is bool b && b;
    private static int     ToInt(object? o) => o switch { int i => i, null => 0, _ => int.TryParse(o.ToString(), out var n) ? n : 0 };
    private static string  FirstNonEmpty(string a, string b) => string.IsNullOrWhiteSpace(a) ? b : a;

    private static void Diff(List<string> d, string label, string? oldV, string? newV)
    {
        oldV = (oldV ?? "").Trim(); newV = (newV ?? "").Trim();
        if (!string.Equals(oldV, newV, StringComparison.Ordinal))
            d.Add($"{label}: {(oldV.Length == 0 ? "(blank)" : oldV)} \u2192 {(newV.Length == 0 ? "(blank)" : newV)}");
    }
}
