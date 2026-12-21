using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IApprovalRepository
{
    Task<ApprovalRecord?> GetByFileRunIdAsync(int fileRunId);
    Task<int> CreateAsync(ApprovalRecord record);
    Task RecordDecisionAsync(int fileRunId, string decision, string reviewedBy, string? rejectReason);
}
