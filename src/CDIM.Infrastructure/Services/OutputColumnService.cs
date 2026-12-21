using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class OutputColumnService : IOutputColumnService
{
    private readonly IOutputColumnRepository _repo;

    public OutputColumnService(IOutputColumnRepository repo) => _repo = repo;

    public Task<IEnumerable<OutputColumn>> GetColumnsAsync(int clientPackageId)
        => _repo.GetByPackageAsync(clientPackageId);

    public Task<OutputColumn?> GetColumnAsync(int outputColumnId)
        => _repo.GetByIdAsync(outputColumnId);

    public async Task<int> AddColumnAsync(OutputColumn column)
    {
        // Auto-assign sort order if not supplied
        if (column.SortOrder == 0)
        {
            var count = await _repo.CountByPackageAsync(column.ClientPackageId);
            column.SortOrder = (count + 1) * 10;
        }
        return await _repo.CreateAsync(column);
    }

    public Task UpdateColumnAsync(OutputColumn column)
        => _repo.UpdateAsync(column);

    public Task DeleteColumnAsync(int outputColumnId)
        => _repo.DeleteAsync(outputColumnId);

    public Task ReorderColumnsAsync(int clientPackageId, IEnumerable<int> orderedIds)
        => _repo.ReorderAsync(clientPackageId, orderedIds);

    public Task<int> CountColumnsAsync(int clientPackageId)
        => _repo.CountByPackageAsync(clientPackageId);

    public Task<IEnumerable<LookupTable>> GetLookupTablesAsync(int clientPackageId)
        => _repo.GetLookupTablesAsync(clientPackageId);

    public Task<LookupTable?> GetLookupTableAsync(int clientPackageId, int lookupTableId)
        => _repo.GetLookupTableAsync(clientPackageId, lookupTableId);

    public Task<int> SaveLookupTableAsync(LookupTable table)
        => _repo.SaveLookupTableAsync(table);
}
