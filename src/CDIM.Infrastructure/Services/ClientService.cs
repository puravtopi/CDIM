using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class ClientService : IClientService
{
    private readonly IClientRepository _repo;

    public ClientService(IClientRepository repo) => _repo = repo;

    public Task<IEnumerable<Client>> GetActiveClientsAsync() =>
        _repo.GetAllActiveAsync();

    public Task<IEnumerable<Client>> GetAllClientsAsync() =>
        _repo.GetAllAsync();

    public Task<Client?> GetClientAsync(int clientId) =>
        _repo.GetByIdAsync(clientId);

    public Task<int> AddClientAsync(Client client) =>
        _repo.CreateAsync(client);

    public Task UpdateClientAsync(Client client) =>
        _repo.UpdateAsync(client);

    public Task SetActiveAsync(int clientId, bool active) =>
        _repo.SetActiveAsync(clientId, active);
}
