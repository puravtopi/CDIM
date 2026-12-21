using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

public class ApprovalService : IApprovalService
{
    private readonly IApprovalRepository _approvalRepo;
    private readonly IFileRunRepository  _fileRunRepo;
    private readonly ILogger<ApprovalService> _logger;

    public ApprovalService(
        IApprovalRepository approvalRepo,
        IFileRunRepository fileRunRepo,
        ILogger<ApprovalService> logger)
    {
        _approvalRepo = approvalRepo;
        _fileRunRepo  = fileRunRepo;
        _logger       = logger;
    }

    public Task<IEnumerable<FileRun>> GetPendingAsync() =>
        _fileRunRepo.GetPendingApprovalAsync();

    public async Task ApproveAsync(int fileRunId, string reviewedBy)
    {
        await _approvalRepo.RecordDecisionAsync(fileRunId, "Approved", reviewedBy, null);
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Approved);
        _logger.LogInformation("FileRun {FileRunId} approved by {Reviewer}", fileRunId, reviewedBy);
    }

    public async Task RejectAsync(int fileRunId, string reviewedBy, string? reason)
    {
        await _approvalRepo.RecordDecisionAsync(fileRunId, "Rejected", reviewedBy, reason);
        await _fileRunRepo.UpdateStatusAsync(fileRunId, FileRunStatus.Rejected);
        _logger.LogInformation("FileRun {FileRunId} rejected by {Reviewer}", fileRunId, reviewedBy);
    }
}
