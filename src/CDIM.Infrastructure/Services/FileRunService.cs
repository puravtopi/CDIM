using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

public class FileRunService : IFileRunService
{
    private readonly IFileRunRepository _fileRunRepo;
    private readonly IApprovalRepository _approvalRepo;
    private readonly ILogger<FileRunService> _logger;

    public FileRunService(
        IFileRunRepository fileRunRepo,
        IApprovalRepository approvalRepo,
        ILogger<FileRunService> logger)
    {
        _fileRunRepo  = fileRunRepo;
        _approvalRepo = approvalRepo;
        _logger       = logger;
    }

    /// <summary>
    /// Saves the uploaded file to disk and creates a FileRun record.
    /// Returns the new FileRunId.
    /// </summary>
    public async Task<int> UploadAsync(int clientId, IFormFile file, string uploadedBy)
    {
        // Save to a temp staging location; replace with configurable path / S3 etc.
        string stagingDir = Path.Combine(Path.GetTempPath(), "CDIM", "uploads");
        Directory.CreateDirectory(stagingDir);

        string safeName = Path.GetFileNameWithoutExtension(file.FileName)
            + "_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss")
            + Path.GetExtension(file.FileName);
        string filePath = Path.Combine(stagingDir, safeName);

        await using (var stream = File.Create(filePath))
        {
            await file.CopyToAsync(stream);
        }

        var run = new FileRun
        {
            ClientId         = clientId,
            FileName         = filePath,
            OriginalFileName = file.FileName,
            Status           = FileRunStatus.Uploaded,
            UploadedBy       = uploadedBy,
            UploadedAt       = DateTime.UtcNow
        };

        int fileRunId = await _fileRunRepo.CreateAsync(run);

        // Immediately queue validation (replace with background job / queue in prod)
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Validating);

        _logger.LogInformation("FileRun {FileRunId} created for client {ClientId} — {FileName}",
            fileRunId, clientId, file.FileName);

        return fileRunId;
    }

    /// <inheritdoc />
    public async Task<int> SaveProcessingResultAsync(
        int clientId,
        string originalFileName,
        ProcessingResult result,
        string uploadedBy,
        string? outputFilePath = null,
        int? clientPackageId = null)
    {
        var run = new FileRun
        {
            ClientId         = clientId,
            FileName         = result.ScrubbedFileName,
            OriginalFileName = originalFileName,
            RecordCount      = result.TotalRecords,
            ValidRecords     = result.ValidRecords,
            ErrorCount       = result.ErrorCount,
            WarningCount     = result.WarningCount,
            Status           = FileRunStatus.Validating,
            UploadedBy       = uploadedBy,
            UploadedAt       = DateTime.UtcNow,
            ClientPackageId  = clientPackageId
        };

        int fileRunId = await _fileRunRepo.CreateAsync(run);

        // Store path to scrubbed output file if provided
        if (!string.IsNullOrEmpty(outputFilePath))
        {
            await _fileRunRepo.SetOutputFilePathAsync(fileRunId, outputFilePath);
        }

        // Bulk-insert all validation errors / warnings
        if (result.Errors.Count > 0)
        {
            var errors = result.Errors.Select(e => new ValidationError
            {
                FileRunId = fileRunId,
                RowNumber = e.Row,
                RuleCode  = e.RuleCode,
                Severity  = e.Severity,
                FieldName = string.IsNullOrEmpty(e.Field) ? null : e.Field,
                Message   = e.Message,
                Detail    = string.IsNullOrEmpty(e.Employee) ? null : e.Employee
            });
            await _fileRunRepo.BulkInsertErrorsAsync(fileRunId, errors);
        }

        _logger.LogInformation(
            "FileRun {FileRunId} saved — {Records} records, {Errors} errors, {Warnings} warnings",
            fileRunId, result.TotalRecords, result.ErrorCount, result.WarningCount);

        return fileRunId;
    }

    public Task<FileRun?> GetRunAsync(int fileRunId) =>
        _fileRunRepo.GetByIdAsync(fileRunId);

    public Task<IEnumerable<FileRun>> GetRecentRunsAsync(int clientId, int take = 10) =>
        _fileRunRepo.GetByClientAsync(clientId, take);

    public Task<IEnumerable<FileRun>> GetRecentAsync(int take = 20) =>
        _fileRunRepo.GetRecentAsync(take);

    public Task<IEnumerable<ValidationError>> GetErrorsAsync(int fileRunId) =>
        _fileRunRepo.GetErrorsAsync(fileRunId);

    public Task<IEnumerable<FileRun>> GetPendingApprovalAsync() =>
        _fileRunRepo.GetPendingApprovalAsync();

    public async Task SubmitForApprovalAsync(int fileRunId)
    {
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.PendingApproval);
        // Create a pending approval record so RecordDecisionAsync can update it later
        await _approvalRepo.CreateAsync(new ApprovalRecord { FileRunId = fileRunId });
        _logger.LogInformation("FileRun {FileRunId} submitted for approval", fileRunId);
    }

    public async Task ApproveAsync(int fileRunId, string reviewedBy, string? notes = null)
    {
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Approved);
        await _approvalRepo.RecordDecisionAsync(fileRunId, "Approved", reviewedBy, notes);
        _logger.LogInformation("FileRun {FileRunId} approved by {User}", fileRunId, reviewedBy);
    }

    public async Task RejectAsync(int fileRunId, string reviewedBy, string? reason)
    {
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Rejected);
        await _approvalRepo.RecordDecisionAsync(fileRunId, "Rejected", reviewedBy, reason);
        _logger.LogInformation("FileRun {FileRunId} rejected by {User}. Reason: {Reason}",
            fileRunId, reviewedBy, reason);
    }

    public async Task MarkDeliveredAsync(int fileRunId)
    {
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Delivered);
        _logger.LogInformation("FileRun {FileRunId} marked as Delivered", fileRunId);
    }
}
