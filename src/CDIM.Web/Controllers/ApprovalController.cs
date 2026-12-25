using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CDIM.Web.Models.ViewModels;
using CDIM.Core.Models;
using CDIM.Core.Interfaces.Services;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.ApprovalAccess)]        // Admin, ProcessManager
public class ApprovalController : Controller
{
    private readonly ILogger<ApprovalController> _logger;
    private readonly IFileRunService             _fileRunService;
    private readonly IDashboardService           _dashboard;
    private readonly IOutputDeliveryService      _delivery;

    public ApprovalController(
        ILogger<ApprovalController> logger,
        IFileRunService             fileRunService,
        IDashboardService           dashboard,
        IOutputDeliveryService      delivery)
    {
        _delivery       = delivery;
        _logger         = logger;
        _fileRunService = fileRunService;
        _dashboard      = dashboard;
    }

    // GET /Approval            -> Queue tab
    // GET /Approval?review=14  -> Review tab for that activity
    public async Task<IActionResult> Index(int? review, string? from, string? to, bool all = false)
    {
        ViewData["Title"] = "Approval Queue";

        var items = await _dashboard.GetApprovalQueueAsync();
        items = items.Where(i => CDIM.Web.Filters.ClientScope.Has(User, i.ClientName)).ToList();   // only the user's clients
        ViewData["PendingApprovals"] = items.Count;   // the menu badge always counts every pending file

        // default = files received today; pick dates to see earlier ones; all=true lists every pending file
        DateTime? dFrom = ParseDay(from), dTo = ParseDay(to);
        if (!all && !dFrom.HasValue && !dTo.HasValue) dFrom = dTo = DateTime.UtcNow.Date;
        if (all) dFrom = dTo = null;
        int outside = 0;
        if (dFrom.HasValue || dTo.HasValue)
        {
            var f = (dFrom ?? dTo!.Value).Date; var t2 = (dTo ?? dFrom!.Value).Date;
            if (t2 < f) (f, t2) = (t2, f);
            dFrom = f; dTo = t2;
            var inRange = items.Where(i => i.ReceivedAt >= f && i.ReceivedAt < t2.AddDays(1)).ToList();
            outside = items.Count - inRange.Count;
            items = inRange;
        }

        var data = new ApprovalQueueData
        {
            Items       = items,
            RoleLabel   = User.IsInRole("Admin") ? "Admin" : "Process Manager",
            ClientNames = items.Select(i => i.ClientName).Distinct().OrderBy(n => n).ToList(),
            ReviewId    = review,
            DateFrom    = dFrom,
            DateTo      = dTo,
            OutsideRange = outside,
        };
        if (review.HasValue)
            data.Review = await _dashboard.GetActivityDetailAsync(review.Value);

        return View(data);
    }

    private static DateTime? ParseDay(string? s) =>
        DateTime.TryParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;

    // POST /Approval/Approve
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int fileRunId, string? decisionNotes)
    {
        if (string.IsNullOrWhiteSpace(decisionNotes))
        {
            TempData["Warning"] = "Decision notes are required to approve.";
            return RedirectToAction("Index", new { review = fileRunId });
        }
        var reviewer = User.Identity?.Name ?? "Unknown";
        await _fileRunService.ApproveAsync(fileRunId, reviewer, decisionNotes.Trim());
        await AddDecisionCommentAsync(fileRunId, reviewer, "Approved", decisionNotes.Trim());

        _logger.LogInformation("FileRun {FileRunId} approved by {User}", fileRunId, reviewer);
        // save the scrubbed file in the package's SFTP Output Folder
        var delivery = await _delivery.DeliverAsync(fileRunId);
        if (delivery.Success) TempData["Success"] = $"File #{fileRunId} approved. {delivery.Message}.";
        else                  TempData["Warning"] = $"File #{fileRunId} approved, but it was NOT delivered: {delivery.Message}";
        return RedirectToAction("Index");
    }

    // POST /Approval/Reject
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int fileRunId, string? rejectReason, string? decisionNotes = null)
    {
        rejectReason = string.IsNullOrWhiteSpace(rejectReason) ? decisionNotes?.Trim() : rejectReason;
        if (string.IsNullOrWhiteSpace(rejectReason))
        {
            TempData["Warning"] = "Decision notes are required to reject.";
            return RedirectToAction("Index", new { review = fileRunId });
        }
        var reviewer = User.Identity?.Name ?? "Unknown";
        await _fileRunService.RejectAsync(fileRunId, reviewer, rejectReason);
        await AddDecisionCommentAsync(fileRunId, reviewer, "Rejected", rejectReason.Trim());

        _logger.LogInformation("FileRun {FileRunId} rejected by {User}. Reason: {Reason}",
            fileRunId, reviewer, rejectReason);
        TempData["Warning"] = $"File #{fileRunId} rejected. Client will be notified to re-upload.";
        return RedirectToAction("Index");
    }

    // The decision notes typed on the review screen also appear under Activity > Comments.
    private async Task AddDecisionCommentAsync(int fileRunId, string reviewer, string decision, string notes)
    {
        try
        {
            var body = $"{decision} — {notes}";
            if (body.Length > 2000) body = body[..2000];
            await _dashboard.AddCommentAsync(fileRunId, reviewer, User.IsInRole("Admin") ? "Admin" : "Process Manager", body);
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Decision comment for FileRun {Id} could not be saved", fileRunId); }
    }

    // GET /Approval/Download?fileRunId=2
    [HttpGet]
    public async Task<IActionResult> Download(int fileRunId)
    {
        var run = await _fileRunService.GetRunAsync(fileRunId);
        if (run == null || string.IsNullOrEmpty(run.OutputFilePath))
            return NotFound("Output file not yet generated or record not found.");

        if (!System.IO.File.Exists(run.OutputFilePath))
            return NotFound("Output file is no longer available on disk.");

        var bytes    = await System.IO.File.ReadAllBytesAsync(run.OutputFilePath);
        var fileName = Path.GetFileName(run.OutputFilePath);
        var contentType = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            ? "text/csv"
            : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        return this.File(bytes, contentType, fileName);
    }
}
