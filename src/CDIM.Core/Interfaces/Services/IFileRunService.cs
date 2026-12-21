using CDIM.Core.Models;
using Microsoft.AspNetCore.Http;

namespace CDIM.Core.Interfaces.Services;

public interface IFileRunService
{
    Task<int> UploadAsync(int clientId, IFormFile file, string uploadedBy);
    Task<FileRun?> GetRunAsync(int fileRunId);
    Task<IEnumerable<FileRun>> GetRecentRunsAsync(int clientId, int take = 10);
    Task<IEnumerable<FileRun>> GetRecentAsync(int take = 20);
    Task<IEnumerable<ValidationError>> GetErrorsAsync(int fileRunId);
    Task SubmitForApprovalAsync(int fileRunId);
    Task MarkDeliveredAsync(int fileRunId);

    /// <summary>
    /// Persists a completed ProcessingResult to the database.
    /// Creates the FileRun record, bulk-inserts all ValidationErrors,
    /// and optionally stores the path to the scrubbed output file.
    /// Returns the new FileRunId.
    /// </summary>
    Task<int> SaveProcessingResultAsync(
        int clientId,
        string originalFileName,
        ProcessingResult result,
        string uploadedBy,
        string? outputFilePath = null,
        int? clientPackageId = null);

    /// <summary>Returns all FileRuns whose status is PendingApproval.</summary>
    Task<IEnumerable<FileRun>> GetPendingApprovalAsync();

    /// <summary>Marks the run as Approved and records the reviewer's decision.</summary>
    Task ApproveAsync(int fileRunId, string reviewedBy, string? notes = null);

    /// <summary>Marks the run as Rejected and records the reviewer's decision and reason.</summary>
    Task RejectAsync(int fileRunId, string reviewedBy, string? reason);
}
