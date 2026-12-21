using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IOutputColumnRepository
{
    Task<IEnumerable<OutputColumn>> GetByPackageAsync(int clientPackageId);
    Task<OutputColumn?> GetByIdAsync(int outputColumnId);
    Task<int>  CreateAsync(OutputColumn column);
    Task       UpdateAsync(OutputColumn column);
    Task       DeleteAsync(int outputColumnId);
    Task       ReorderAsync(int clientPackageId, IEnumerable<int> orderedIds);
    Task<int>  CountByPackageAsync(int clientPackageId);

    // ── Lookup tables (used by the "Lookup table" output of a mapping) ────
    Task<IEnumerable<LookupTable>> GetLookupTablesAsync(int clientPackageId);
    Task<LookupTable?> GetLookupTableAsync(int clientPackageId, int lookupTableId);
    Task<int>  SaveLookupTableAsync(LookupTable table);
}
