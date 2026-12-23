using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;

namespace CDIM.Web.Filters;

/// <summary>
/// Package audit log: records who did what on a package in Change History -
/// approvals and rejections, manual uploads and submissions, "Run pickup now" and SFTP connection tests.
/// (Setting / column / rule / mapping changes are logged by PackageChangeLogFilter and PackageConfigController;
/// pickup results, auto-approval and delivery are logged by their services.)
/// </summary>
public class PackageAuditFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> Tracked = new(StringComparer.OrdinalIgnoreCase)
    {
        "Approval/Approve", "Approval/Reject",
        "FileProcessing/Upload", "FileProcessing/Submit",
        "PackageConfig/RunPickupNow", "PackageConfig/TestConnection",
    };

    private readonly IPackageHistoryService _history;
    private readonly IFileRunService        _runs;
    private readonly IMemoryCache           _cache;

    public PackageAuditFilter(IPackageHistoryService history, IFileRunService runs, IMemoryCache cache)
    {
        _history = history; _runs = runs; _cache = cache;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
    {
        if (!HttpMethods.IsPost(ctx.HttpContext.Request.Method)) { await next(); return; }
        var key = $"{ctx.RouteData.Values["controller"]}/{ctx.RouteData.Values["action"]}";
        if (!Tracked.Contains(key)) { await next(); return; }

        var args = ctx.ActionArguments;
        var user = ctx.HttpContext.User.Identity?.Name ?? "System";
        string? statusBefore = null;
        int runId = 0;

        if (key.StartsWith("Approval/", StringComparison.OrdinalIgnoreCase))
        {
            runId = ToInt(Arg(args, "fileRunId"));
            try { statusBefore = (await _runs.GetRunAsync(runId))?.Status; } catch { }
        }

        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled) return;

        try
        {
            switch (key.ToLowerInvariant())
            {
                case "approval/approve":
                case "approval/reject":
                {
                    var run = await _runs.GetRunAsync(runId);
                    if (run == null || !run.ClientPackageId.HasValue) return;
                    if (string.Equals(run.Status, statusBefore, StringComparison.OrdinalIgnoreCase)) return;   // nothing was decided
                    bool approve = key.EndsWith("Approve", StringComparison.OrdinalIgnoreCase);
                    var notes = approve ? Str(Arg(args, "decisionNotes")) : FirstNonEmpty(Str(Arg(args, "rejectReason")), Str(Arg(args, "decisionNotes")));
                    await _history.LogAsync(run.ClientPackageId.Value, user,
                        $"File {(approve ? "approved" : "rejected")}: {run.OriginalFileName} (run #{run.FileRunId})",
                        string.IsNullOrWhiteSpace(notes) ? null : (approve ? "Notes: " : "Reason: ") + notes.Trim());
                    break;
                }
                case "fileprocessing/upload":
                {
                    if (executed.Result is not RedirectToActionResult) return;   // validation / processing error
                    var vm = Arg(args, "vm");
                    int pkg = ToInt(Prop(vm, "PackageId"));
                    var file = Prop(vm, "File") as IFormFile;
                    await _history.LogAsync(pkg, user, $"File uploaded manually and processed: {file?.FileName}");
                    break;
                }
                case "fileprocessing/submit":
                {
                    var rk = Str(Arg(args, "runKey"));
                    if (!_cache.TryGetValue<int>($"{rk}_dbId", out var id) || id <= 0) return;
                    var run = await _runs.GetRunAsync(id);
                    if (run == null || !run.ClientPackageId.HasValue) return;
                    await _history.LogAsync(run.ClientPackageId.Value, user, $"File submitted for approval: {run.OriginalFileName} (run #{run.FileRunId})");
                    break;
                }
                case "packageconfig/runpickupnow":
                {
                    var j = (executed.Result as JsonResult)?.Value;
                    await _history.LogAsync(ToInt(Arg(args, "clientPackageId")), user, "Pickup started manually (Run pickup now)",
                        Str(Prop(j, "message")));
                    break;
                }
                case "packageconfig/testconnection":
                {
                    var j = (executed.Result as JsonResult)?.Value;
                    bool ok = Prop(j, "success") is true;
                    await _history.LogAsync(ToInt(Arg(args, "clientPackageId")), user,
                        ok ? "SFTP connection test passed" : "SFTP connection test failed",
                        $"{Str(Arg(args, "host"))}:{Str(Arg(args, "port"))} as {Str(Arg(args, "username"))}\n{Str(Prop(j, "message"))}");
                    break;
                }
            }
        }
        catch { /* the audit log must never break the request */ }
    }

    private static object? Arg(IDictionary<string, object?> a, string name) =>
        a.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
    private static object? Prop(object? o, string name) => o?.GetType().GetProperty(name)?.GetValue(o);
    private static string  Str(object? o) => o?.ToString() ?? string.Empty;
    private static int     ToInt(object? o) => o switch { int i => i, null => 0, _ => int.TryParse(o.ToString(), out var n) ? n : 0 };
    private static string  FirstNonEmpty(string a, string b) => string.IsNullOrWhiteSpace(a) ? b : a;
}
