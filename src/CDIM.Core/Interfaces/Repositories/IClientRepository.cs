using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IClientRepository
{
    Task<IEnumerable<Client>> GetAllActiveAsync();
    Task<IEnumerable<Client>> GetAllAsync();          // includes inactive — for admin list
    Task<Client?> GetByIdAsync(int clientId);
    Task<int>     CreateAsync(Client client);
    Task          UpdateAsync(Client client);
    Task          SetActiveAsync(int clientId, bool active);
    Task          DeactivateAsync(int clientId);      // kept for backward compat
}
