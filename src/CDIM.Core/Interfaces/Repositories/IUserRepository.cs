using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int userId);
    Task<User?> GetByEmailAsync(string email);
    Task<IEnumerable<User>> GetAllAsync(string? search = null, string? role = null, string? client = null);
    Task<int> CreateAsync(User user);
    Task UpdateAsync(User user);
    Task SetActiveAsync(int userId, bool isActive);
    Task DeleteAsync(int userId);
    Task UpdateLastActiveAsync(int userId);
    Task UpdatePasswordHashAsync(int userId, string passwordHash);
}
