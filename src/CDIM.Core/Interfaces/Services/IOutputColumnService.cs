using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IOutputColumnService
{
    Task<IEnumerable<OutputColumn>> GetColumnsAsync(int clientPackageId);
    Task<OutputColumn?> GetColumnAsync(int outputColumnId);
    Task<int>  AddColumnAsync(OutputColumn column);
    Task       UpdateColumnAsync(OutputColumn column);
    Task       DeleteColumnAsync(int outputColumnId);
    Task       ReorderColumnsAsync(int clientPackageId, IEnumerable<int> orderedIds);
    Task<int>  CountColumnsAsync(int clientPackageId);

    Task<IEnumerable<LookupTable>> GetLookupTablesAsync(int clientPackageId);
    Task<LookupTable?> GetLookupTableAsync(int clientPackageId, int lookupTableId);
    Task<int>  SaveLookupTableAsync(LookupTable table);
}
