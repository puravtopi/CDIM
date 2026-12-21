using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class ClientRepository : IClientRepository
{
    private readonly IDbConnectionFactory _db;

    public ClientRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<Client>> GetAllActiveAsync()
    {
        const string sql = """
            SELECT c.ClientId,
                   c.Name,
                   c.IsActive,
                   c.CreatedAt,
                   dp.PackageName      AS DefaultPackageName,
                   dp.SftpInboundPath  AS DefaultSftpInboundPath,
                   dp.SftpOutboundPath AS DefaultSftpOutboundPath,
                   COALESCE(pc.PackageCount, 0) AS PackageCount
            FROM   Clients c
            LEFT JOIN ClientPackages dp
                   ON dp.ClientId = c.ClientId AND dp.IsDefault = 1
            LEFT JOIN (
                SELECT ClientId, COUNT(*) AS PackageCount
                FROM   ClientPackages
                GROUP  BY ClientId
            ) pc ON pc.ClientId = c.ClientId
            WHERE  c.IsActive = 1
            ORDER  BY c.Name
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<Client>(sql);
    }

    public async Task<IEnumerable<Client>> GetAllAsync()
    {
        const string sql = """
            SELECT c.ClientId,
                   c.Name,
                   c.IsActive,
                   c.CreatedAt,
                   dp.PackageName      AS DefaultPackageName,
                   dp.SftpInboundPath  AS DefaultSftpInboundPath,
                   dp.SftpOutboundPath AS DefaultSftpOutboundPath,
                   COALESCE(pc.PackageCount, 0) AS PackageCount
            FROM   Clients c
            LEFT JOIN ClientPackages dp
                   ON dp.ClientId = c.ClientId AND dp.IsDefault = 1
            LEFT JOIN (
                SELECT ClientId, COUNT(*) AS PackageCount
                FROM   ClientPackages
                GROUP  BY ClientId
            ) pc ON pc.ClientId = c.ClientId
            ORDER  BY c.Name
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<Client>(sql);
    }

    public async Task<Client?> GetByIdAsync(int clientId)
    {
        const string sql = """
            SELECT c.ClientId,
                   c.Name,
                   c.IsActive,
                   c.CreatedAt,
                   dp.PackageName      AS DefaultPackageName,
                   dp.SftpInboundPath  AS DefaultSftpInboundPath,
                   dp.SftpOutboundPath AS DefaultSftpOutboundPath,
                   COALESCE(pc.PackageCount, 0) AS PackageCount
            FROM   Clients c
            LEFT JOIN ClientPackages dp
                   ON dp.ClientId = c.ClientId AND dp.IsDefault = 1
            LEFT JOIN (
                SELECT ClientId, COUNT(*) AS PackageCount
                FROM   ClientPackages
                GROUP  BY ClientId
            ) pc ON pc.ClientId = c.ClientId
            WHERE  c.ClientId = @ClientId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<Client>(sql, new { ClientId = clientId });
    }

    public async Task<int> CreateAsync(Client client)
    {
        const string sql = """
            INSERT INTO Clients (Name, IsActive)
            VALUES (@Name, @IsActive);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, client);
    }

    public async Task UpdateAsync(Client client)
    {
        const string sql = """
            UPDATE Clients
            SET    Name     = @Name,
                   IsActive = @IsActive
            WHERE  ClientId = @ClientId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, client);
    }

    public async Task SetActiveAsync(int clientId, bool active)
    {
        const string sql = "UPDATE Clients SET IsActive = @Active WHERE ClientId = @ClientId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { ClientId = clientId, Active = active });
    }

    // backward compat
    public Task DeactivateAsync(int clientId) => SetActiveAsync(clientId, false);
}
