namespace CDIM.Core.Interfaces.Services;

public class AutoApprovalResult
{
    /// <summary>True when the run had no errors or warnings and was approved by the system.</summary>
    public bool Approved  { get; set; }
    /// <summary>True when the scrubbed file was also saved in the package's SFTP Output Folder.</summary>
    public bool Delivered { get; set; }
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// A processed file that has no errors and no warnings needs no human review: it is approved directly and the
/// scrubbed file is saved to the package's Output Folder. Anything else is left for the approval queue.
/// </summary>
public interface IAutoApprovalService
{
    /// <summary>Call after the run has been submitted for approval.</summary>
    Task<AutoApprovalResult> TryAutoApproveAsync(int fileRunId, int totalRecords, int errorCount, int warningCount);
}
