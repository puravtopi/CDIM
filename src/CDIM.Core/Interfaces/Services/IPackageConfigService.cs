using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IPackageConfigService
{
    Task<PackageConfig?> GetByClientAsync(int clientId);
    Task SaveAsync(PackageConfig config, string updatedBy);
}
