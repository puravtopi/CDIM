using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class SourceFieldService : ISourceFieldService
{
    private readonly ISourceFieldRepository _repo;

    public SourceFieldService(ISourceFieldRepository repo) => _repo = repo;

    public Task<IEnumerable<SourceField>> GetFieldsAsync(int clientPackageId)
        => _repo.GetByPackageAsync(clientPackageId);

    public async Task<int> SaveFieldAsync(SourceField field)
    {
        if (field.FieldId == 0)
            return await _repo.CreateAsync(field);

        await _repo.UpdateAsync(field);
        return field.FieldId;
    }

    public Task DeleteFieldAsync(int fieldId)
        => _repo.DeleteAsync(fieldId);

    public Task BulkInsertAsync(int clientPackageId, IEnumerable<string> fieldNames)
        => _repo.BulkInsertAsync(clientPackageId, fieldNames);
}
