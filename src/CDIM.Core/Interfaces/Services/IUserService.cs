using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IUserService
{
    Task<User?> AuthenticateAsync(string email, string password);
    Task<IEnumerable<User>> GetUsersAsync(string? search = null, string? role = null, string? client = null);
    Task<User?> GetUserAsync(int userId);
    Task InviteUserAsync(string fullName, string email, string role, string clientAccess);
    Task UpdateUserAsync(int userId, string fullName, string role, string clientAccess);
    Task SetActiveAsync(int userId, bool isActive);
    Task DeleteUserAsync(int userId);
    Task TouchLastActiveAsync(int userId);
    Task ChangePasswordHashAsync(int userId, string passwordHash);
}
