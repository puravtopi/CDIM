using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IClientPackageRepository
{
    Task<IEnumerable<ClientPackage>> GetByClientAsync(int clientId);
    Task<ClientPackage?> GetByIdAsync(int clientPackageId);
    Task<IEnumerable<PackageListRow>> GetAllWithLastRunAsync();
    Task<int>  CreateAsync(ClientPackage pkg);
    Task       UpdateAsync(ClientPackage pkg);
    Task       SetDefaultAsync(int clientId, int clientPackageId);
    Task       SetActiveAsync(int clientPackageId, bool active);
}
