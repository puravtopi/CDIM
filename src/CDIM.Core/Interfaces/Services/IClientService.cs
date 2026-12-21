using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IClientService
{
    Task<IEnumerable<Client>> GetActiveClientsAsync();
    Task<IEnumerable<Client>> GetAllClientsAsync();       // includes inactive
    Task<Client?> GetClientAsync(int clientId);
    Task<int> AddClientAsync(Client client);
    Task UpdateClientAsync(Client client);
    Task SetActiveAsync(int clientId, bool active);
}
