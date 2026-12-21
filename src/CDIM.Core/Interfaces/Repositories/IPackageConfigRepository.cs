using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IPackageConfigRepository
{
    Task<PackageConfig?> GetByClientIdAsync(int clientId);
    Task<PackageConfig?> GetByIdAsync(int configId);
    Task<int> CreateAsync(PackageConfig config);
    Task UpdateAsync(PackageConfig config);
}
