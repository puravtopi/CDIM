using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IApprovalService
{
    Task<IEnumerable<FileRun>> GetPendingAsync();
    Task ApproveAsync(int fileRunId, string reviewedBy);
    Task RejectAsync(int fileRunId, string reviewedBy, string? reason);
}
