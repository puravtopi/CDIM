using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface ISourceFieldService
{
    Task<IEnumerable<SourceField>> GetFieldsAsync(int clientPackageId);
    Task<int>                      SaveFieldAsync(SourceField field);
    Task                           DeleteFieldAsync(int fieldId);
    Task                           BulkInsertAsync(int clientPackageId, IEnumerable<string> fieldNames);
}
