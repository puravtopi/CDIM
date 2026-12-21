using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface ISourceFieldRepository
{
    Task<IEnumerable<SourceField>> GetByPackageAsync(int clientPackageId);
    Task<int>                      CreateAsync(SourceField field);
    Task                           UpdateAsync(SourceField field);
    Task                           DeleteAsync(int fieldId);
    Task                           BulkInsertAsync(int clientPackageId, IEnumerable<string> fieldNames);
}
