using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

public class UserService : IUserService
{
    private readonly IUserRepository _repo;
    private readonly ILogger<UserService> _logger;

    public UserService(IUserRepository repo, ILogger<UserService> logger)
    {
        _repo   = repo;
        _logger = logger;
    }

    /// <summary>
    /// Verifies credentials using BCrypt.Net-Next.
    /// The DB seed stores hashes generated with BCrypt.HashPassword(pwd, workFactor: 12).
    /// </summary>
    public async Task<User?> AuthenticateAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return null;

        var user = await _repo.GetByEmailAsync(email.Trim().ToLowerInvariant());
        if (user is null || !user.IsActive)
        {
            _logger.LogWarning("Login attempt for unknown or inactive account: {Email}", email);
            return null;
        }

        bool valid;
        try
        {
            valid = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "BCrypt.Verify failed for {Email}", email);
            return null;
        }

        if (!valid)
        {
            _logger.LogWarning("Invalid password for {Email}", email);
            return null;
        }

        await _repo.UpdateLastActiveAsync(user.UserId);
        _logger.LogInformation("Authenticated user {Email} (UserId={UserId}, Role={Role})",
            user.Email, user.UserId, user.Role);
        return user;
    }

    public Task<IEnumerable<User>> GetUsersAsync(string? search = null,
        string? role = null, string? client = null) =>
        _repo.GetAllAsync(search, role, client);

    public Task<User?> GetUserAsync(int userId) =>
        _repo.GetByIdAsync(userId);

    public async Task InviteUserAsync(string fullName, string email, string role, string clientAccess)
    {
        // Generate a temporary password hash (user will reset on first login)
        // TODO: send invitation email with reset link
        string tempHash = "$2a$12$invite_placeholder_hash";

        var user = new User
        {
            FullName     = fullName,
            Email        = email,
            PasswordHash = tempHash,
            Role         = role,
            ClientAccess = clientAccess,
            IsActive     = true
        };

        int userId = await _repo.CreateAsync(user);
        _logger.LogInformation("Invited user {Email} with role {Role} (UserId={UserId})",
            email, role, userId);
    }

    public async Task UpdateUserAsync(int userId, string fullName, string role, string clientAccess)
    {
        var user = await _repo.GetByIdAsync(userId)
            ?? throw new InvalidOperationException($"User {userId} not found.");

        user.FullName     = fullName;
        user.Role         = role;
        user.ClientAccess = clientAccess;

        await _repo.UpdateAsync(user);
    }

    public Task SetActiveAsync(int userId, bool isActive) =>
        _repo.SetActiveAsync(userId, isActive);

    public Task DeleteUserAsync(int userId) =>
        _repo.DeleteAsync(userId);

    public Task TouchLastActiveAsync(int userId) =>
        _repo.UpdateLastActiveAsync(userId);

    public Task ChangePasswordHashAsync(int userId, string passwordHash) =>
        _repo.UpdatePasswordHashAsync(userId, passwordHash);
}
