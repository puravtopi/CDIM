using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class PackageConfigRepository : IPackageConfigRepository
{
    private readonly IDbConnectionFactory _db;

    public PackageConfigRepository(IDbConnectionFactory db) => _db = db;

    public async Task<PackageConfig?> GetByClientIdAsync(int clientId)
    {
        const string sql = """
            SELECT pc.ConfigId, pc.ClientId, pc.PackageName, pc.Version,
                   pc.RequireSsnForActive, pc.EnforceDateFormat, pc.DuplicateSsnCheck,
                   pc.ValidateStatusValues, pc.AutoMapStatusValues,
                   pc.RequireManifestCount, pc.AllowPartialDelivery,
                   pc.ErrorThresholdPct, pc.DeliveryMethod, pc.SftpOutboundPath,
                   pc.IsActive, pc.LastUpdatedBy, pc.LastUpdatedAt,
                   c.Name AS ClientName
            FROM   PackageConfigs pc
            INNER  JOIN Clients c ON c.ClientId = pc.ClientId
            WHERE  pc.ClientId = @ClientId AND pc.IsActive = 1
            ORDER  BY pc.LastUpdatedAt DESC
            LIMIT  1
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<PackageConfig>(sql, new { ClientId = clientId });
    }

    public async Task<PackageConfig?> GetByIdAsync(int configId)
    {
        const string sql = """
            SELECT pc.ConfigId, pc.ClientId, pc.PackageName, pc.Version,
                   pc.RequireSsnForActive, pc.EnforceDateFormat, pc.DuplicateSsnCheck,
                   pc.ValidateStatusValues, pc.AutoMapStatusValues,
                   pc.RequireManifestCount, pc.AllowPartialDelivery,
                   pc.ErrorThresholdPct, pc.DeliveryMethod, pc.SftpOutboundPath,
                   pc.IsActive, pc.LastUpdatedBy, pc.LastUpdatedAt,
                   c.Name AS ClientName
            FROM   PackageConfigs pc
            INNER  JOIN Clients c ON c.ClientId = pc.ClientId
            WHERE  pc.ConfigId = @ConfigId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<PackageConfig>(sql, new { ConfigId = configId });
    }

    public async Task<int> CreateAsync(PackageConfig config)
    {
        const string sql = """
            INSERT INTO PackageConfigs
                (ClientId, PackageName, Version, RequireSsnForActive, EnforceDateFormat,
                 DuplicateSsnCheck, ValidateStatusValues, AutoMapStatusValues,
                 RequireManifestCount, AllowPartialDelivery, ErrorThresholdPct,
                 DeliveryMethod, SftpOutboundPath, LastUpdatedBy)
            VALUES
                (@ClientId, @PackageName, @Version, @RequireSsnForActive, @EnforceDateFormat,
                 @DuplicateSsnCheck, @ValidateStatusValues, @AutoMapStatusValues,
                 @RequireManifestCount, @AllowPartialDelivery, @ErrorThresholdPct,
                 @DeliveryMethod, @SftpOutboundPath, @LastUpdatedBy);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, config);
    }

    public async Task UpdateAsync(PackageConfig config)
    {
        const string sql = """
            UPDATE PackageConfigs
            SET    PackageName          = @PackageName,
                   RequireSsnForActive  = @RequireSsnForActive,
                   EnforceDateFormat    = @EnforceDateFormat,
                   DuplicateSsnCheck    = @DuplicateSsnCheck,
                   ValidateStatusValues = @ValidateStatusValues,
                   AutoMapStatusValues  = @AutoMapStatusValues,
                   RequireManifestCount = @RequireManifestCount,
                   AllowPartialDelivery = @AllowPartialDelivery,
                   ErrorThresholdPct    = @ErrorThresholdPct,
                   DeliveryMethod       = @DeliveryMethod,
                   SftpOutboundPath     = @SftpOutboundPath,
                   LastUpdatedBy        = @LastUpdatedBy
            WHERE  ConfigId = @ConfigId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, config);
    }
}
