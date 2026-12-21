using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IClientPackageService
{
    Task<IEnumerable<ClientPackage>> GetPackagesAsync(int clientId);
    Task<IEnumerable<PackageListRow>> GetAllPackagesAsync();
    Task<ClientPackage?> GetPackageAsync(int clientPackageId);
    Task<int>  AddPackageAsync(ClientPackage pkg);
    Task       UpdatePackageAsync(ClientPackage pkg);
    Task       SetDefaultAsync(int clientId, int clientPackageId);
    Task       SetActiveAsync(int clientPackageId, bool active);
}
