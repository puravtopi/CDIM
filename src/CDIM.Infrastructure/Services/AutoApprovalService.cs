using CDIM.Core.Interfaces.Services;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

public class AutoApprovalService : IAutoApprovalService
{
    public const string Reviewer = "System (auto-approved)";
    private const string Note = "No errors or warnings found - approved automatically.";

    private readonly IFileRunService        _runs;
    private readonly IOutputDeliveryService _delivery;
    private readonly IDashboardService      _dashboard;
    private readonly INotificationService   _notes;
    private readonly IPackageHistoryService _history;
    private readonly ILogger<AutoApprovalService> _logger;

    public AutoApprovalService(IFileRunService runs, IOutputDeliveryService delivery, IDashboardService dashboard,
                               INotificationService notes, IPackageHistoryService history, ILogger<AutoApprovalService> logger)
    {
        _history = history; _runs = runs; _delivery = delivery; _dashboard = dashboard; _notes = notes; _logger = logger;
    }

    public async Task<AutoApprovalResult> TryAutoApproveAsync(int fileRunId, int totalRecords, int errorCount, int warningCount)
    {
        var res = new AutoApprovalResult();
        if (totalRecords <= 0 || errorCount > 0 || warningCount > 0)
        {
            res.Message = "Sent to the approval queue for review.";
            return res;
        }

        try
        {
            await _runs.ApproveAsync(fileRunId, Reviewer, Note);
            res.Approved = true;
            var run = await _runs.GetRunAsync(fileRunId);
            await _history.LogAsync(run?.ClientPackageId ?? 0, Reviewer, $"File approved automatically: {run?.OriginalFileName} (run #{fileRunId})", Note);
            try { await _dashboard.AddCommentAsync(fileRunId, Reviewer, "System", "Approved - " + Note); }
            catch (Exception ex) { _logger.LogWarning(ex, "Auto-approval comment for run {Id} was not saved", fileRunId); }

            var d = await _delivery.DeliverAsync(fileRunId);   // also posts the delivered / failed notification
            res.Delivered = d.Success;
            res.Message = d.Success
                ? "No errors or warnings - approved automatically. " + d.Message
                : "No errors or warnings - approved automatically, but the file was NOT delivered: " + d.Message;
            _logger.LogInformation("FileRun {Id} auto-approved (delivered: {Delivered})", fileRunId, d.Success);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Auto-approval of run {Id} failed", fileRunId);
            res.Message = "Auto-approval failed (" + ex.Message + ") - the file is waiting in the approval queue.";
            await _notes.AddAsync("warning", "Auto-approval failed", res.Message, null, fileRunId, "Auto approval");
        }
        return res;
    }
}
