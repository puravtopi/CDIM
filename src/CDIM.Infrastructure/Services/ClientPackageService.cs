using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class ClientPackageService : IClientPackageService
{
    private readonly IClientPackageRepository _repo;

    public ClientPackageService(IClientPackageRepository repo) => _repo = repo;

    public Task<IEnumerable<ClientPackage>> GetPackagesAsync(int clientId) =>
        _repo.GetByClientAsync(clientId);

    public Task<IEnumerable<PackageListRow>> GetAllPackagesAsync() =>
        _repo.GetAllWithLastRunAsync();

    public Task<ClientPackage?> GetPackageAsync(int clientPackageId) =>
        _repo.GetByIdAsync(clientPackageId);

    public Task<int> AddPackageAsync(ClientPackage pkg) =>
        _repo.CreateAsync(pkg);

    public Task UpdatePackageAsync(ClientPackage pkg) =>
        _repo.UpdateAsync(pkg);

    public Task SetDefaultAsync(int clientId, int clientPackageId) =>
        _repo.SetDefaultAsync(clientId, clientPackageId);

    public Task SetActiveAsync(int clientPackageId, bool active) =>
        _repo.SetActiveAsync(clientPackageId, active);
}
