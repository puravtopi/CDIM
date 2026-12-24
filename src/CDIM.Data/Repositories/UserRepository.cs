using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class UserRepository : IUserRepository
{
    private readonly IDbConnectionFactory _db;

    public UserRepository(IDbConnectionFactory db) => _db = db;

    public async Task<User?> GetByIdAsync(int userId)
    {
        const string sql = """
            SELECT UserId, FullName, Email, PasswordHash, Role,
                   ClientAccess, IsActive, LastActiveAt, CreatedAt
            FROM   Users
            WHERE  UserId = @UserId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<User>(sql, new { UserId = userId });
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        const string sql = """
            SELECT UserId, FullName, Email, PasswordHash, Role,
                   ClientAccess, IsActive, LastActiveAt, CreatedAt
            FROM   Users
            WHERE  LOWER(TRIM(Email)) = LOWER(TRIM(@Email)) AND IsActive = 1
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<User>(sql, new { Email = email });
    }

    public async Task<IEnumerable<User>> GetAllAsync(string? search = null,
        string? role = null, string? client = null)
    {
        // Build dynamic WHERE clause safely
        var conditions = new List<string>();
        var p = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(search))
        {
            conditions.Add("(FullName LIKE @Search OR Email LIKE @Search)");
            p.Add("Search", $"%{search}%");
        }
        if (!string.IsNullOrWhiteSpace(role))
        {
            conditions.Add("Role = @Role");
            p.Add("Role", role);
        }
        if (!string.IsNullOrWhiteSpace(client) && client != "All")
        {
            conditions.Add("(ClientAccess = @Client OR ClientAccess = 'All')");
            p.Add("Client", client);
        }

        string where = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : string.Empty;

        string sql = $"""
            SELECT UserId, FullName, Email, Role, ClientAccess, IsActive, LastActiveAt, CreatedAt
            FROM   Users
            {where}
            ORDER  BY FullName
            """;

        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<User>(sql, p);
    }

    public async Task<int> CreateAsync(User user)
    {
        const string sql = """
            INSERT INTO Users (FullName, Email, PasswordHash, Role, ClientAccess, IsActive, CreatedAt)
            VALUES (@FullName, @Email, @PasswordHash, @Role, @ClientAccess, 1, NOW());
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, user);
    }

    public async Task UpdateAsync(User user)
    {
        const string sql = """
            UPDATE Users
            SET    FullName      = @FullName,
                   Role          = @Role,
                   ClientAccess  = @ClientAccess
            WHERE  UserId = @UserId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, user);
    }

    public async Task SetActiveAsync(int userId, bool isActive)
    {
        const string sql = "UPDATE Users SET IsActive = @IsActive WHERE UserId = @UserId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { UserId = userId, IsActive = isActive ? 1 : 0 });
    }

    public async Task DeleteAsync(int userId)
    {
        const string sql = "DELETE FROM Users WHERE UserId = @UserId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { UserId = userId });
    }

    public async Task UpdateLastActiveAsync(int userId)
    {
        const string sql = "UPDATE Users SET LastActiveAt = NOW() WHERE UserId = @UserId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { UserId = userId });
    }

    public async Task UpdatePasswordHashAsync(int userId, string passwordHash)
    {
        const string sql = "UPDATE Users SET PasswordHash = @PasswordHash WHERE UserId = @UserId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { UserId = userId, PasswordHash = passwordHash });
    }
}
