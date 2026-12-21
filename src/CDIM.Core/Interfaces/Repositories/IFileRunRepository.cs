using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IFileRunRepository
{
    Task<FileRun?> GetByIdAsync(int fileRunId);
    Task<IEnumerable<FileRun>> GetByClientAsync(int clientId, int take = 10);
    Task<IEnumerable<FileRun>> GetRecentAsync(int take = 20);
    Task<IEnumerable<FileRun>> GetPendingApprovalAsync();
    Task<int> CreateAsync(FileRun fileRun);
    Task UpdateStatusAsync(int fileRunId, string status, int? recordCount = null,
        int? validRecords = null, int? errorCount = null, int? warningCount = null);
    Task SetOutputFilePathAsync(int fileRunId, string path);
    Task<IEnumerable<ValidationError>> GetErrorsAsync(int fileRunId);
    Task BulkInsertErrorsAsync(int fileRunId, IEnumerable<ValidationError> errors);
}
