using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class PackageConfigService : IPackageConfigService
{
    private readonly IPackageConfigRepository _repo;

    public PackageConfigService(IPackageConfigRepository repo) => _repo = repo;

    public Task<PackageConfig?> GetByClientAsync(int clientId) =>
        _repo.GetByClientIdAsync(clientId);

    public async Task SaveAsync(PackageConfig config, string updatedBy)
    {
        config.LastUpdatedBy = updatedBy;

        var existing = await _repo.GetByClientIdAsync(config.ClientId);
        if (existing is null)
        {
            await _repo.CreateAsync(config);
        }
        else
        {
            config.ConfigId = existing.ConfigId;
            await _repo.UpdateAsync(config);
        }
    }
}
