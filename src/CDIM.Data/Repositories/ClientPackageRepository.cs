using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class ClientPackageRepository : IClientPackageRepository
{
    private readonly IDbConnectionFactory _db;

    public ClientPackageRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<PackageListRow>> GetAllWithLastRunAsync()
    {
        // LEFT JOIN to the most-recent FileRun per package (using a correlated subquery)
        const string sql = """
            SELECT
                cp.ClientPackageId,
                cp.ClientId,
                c.Name           AS ClientName,
                cp.PackageName,
                cp.SftpInboundPath,
                cp.FileNamePattern,
                cp.PickupDays,
                cp.PickupTime,
                cp.IsActive,
                fr.FileRunId     AS LastFileRunId,
                fr.Status        AS LastRunStatus,
                fr.ErrorCount    AS LastRunErrorCount,
                fr.WarningCount  AS LastRunWarnCount,
                fr.UploadedAt    AS LastRunAt
            FROM  ClientPackages cp
            JOIN  Clients c ON c.ClientId = cp.ClientId
            LEFT JOIN FileRuns fr
                ON fr.FileRunId = (
                    SELECT FileRunId
                    FROM   FileRuns
                    WHERE  ClientId = cp.ClientId
                    ORDER  BY UploadedAt DESC
                    LIMIT  1
                )
            ORDER BY c.Name, cp.PackageName
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<PackageListRow>(sql);
    }

    public async Task<IEnumerable<ClientPackage>> GetByClientAsync(int clientId)
    {
        const string sql = """
            SELECT cp.ClientPackageId, cp.ClientId, cp.PackageName,
                   cp.SftpInboundPath, cp.SftpOutboundPath,
                   cp.IsDefault, cp.IsActive, cp.CreatedAt,
                   c.Name AS ClientName
            FROM   ClientPackages cp
            JOIN   Clients        c  ON c.ClientId = cp.ClientId
            WHERE  cp.ClientId = @ClientId
            ORDER  BY cp.IsDefault DESC, cp.PackageName
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<ClientPackage>(sql, new { ClientId = clientId });
    }

    public async Task<ClientPackage?> GetByIdAsync(int clientPackageId)
    {
        const string sql = """
            SELECT cp.ClientPackageId, cp.ClientId, cp.PackageName,
                   cp.IsDefault, cp.IsActive, cp.CreatedAt,
                   c.Name AS ClientName,
                   cp.EffectiveFrom, cp.EffectiveTo,
                   cp.FileType, cp.Delimiter, cp.HeaderRow, cp.FileEncoding,
                   cp.FileNamePattern, cp.GpgDecryption, cp.SampleFilePath, cp.SheetNameInbound,
                   cp.PickupDays, cp.PickupTime, cp.PickupTimeZone,
                   cp.SftpInboundPath, cp.SftpOutboundPath,
                   cp.SftpHost, cp.SftpPort, cp.SftpUsername, cp.SftpAuthType,
                   cp.SftpPickupFolder, cp.SftpArchiveFolder, cp.SftpOutputFolder,
                   cp.OutputFileName, cp.OutputFormat, cp.OutputSheetName
            FROM   ClientPackages cp
            JOIN   Clients        c  ON c.ClientId = cp.ClientId
            WHERE  cp.ClientPackageId = @ClientPackageId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<ClientPackage>(sql,
            new { ClientPackageId = clientPackageId });
    }

    public async Task<int> CreateAsync(ClientPackage pkg)
    {
        const string sql = """
            INSERT INTO ClientPackages
                (ClientId, PackageName, SftpInboundPath, SftpOutboundPath, IsDefault, IsActive,
                 EffectiveFrom, EffectiveTo,
                 FileType, Delimiter, HeaderRow, FileEncoding, FileNamePattern, GpgDecryption,
                 SampleFilePath, SheetNameInbound,
                 PickupDays, PickupTime, PickupTimeZone,
                 SftpHost, SftpPort, SftpUsername, SftpAuthType,
                 SftpPickupFolder, SftpArchiveFolder, SftpOutputFolder,
                 OutputFileName, OutputFormat, OutputSheetName)
            VALUES
                (@ClientId, @PackageName, @SftpInboundPath, @SftpOutboundPath, @IsDefault, @IsActive,
                 @EffectiveFrom, @EffectiveTo,
                 @FileType, @Delimiter, @HeaderRow, @FileEncoding, @FileNamePattern, @GpgDecryption,
                 @SampleFilePath, @SheetNameInbound,
                 @PickupDays, @PickupTime, @PickupTimeZone,
                 @SftpHost, @SftpPort, @SftpUsername, @SftpAuthType,
                 @SftpPickupFolder, @SftpArchiveFolder, @SftpOutputFolder,
                 @OutputFileName, @OutputFormat, @OutputSheetName);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, pkg);
    }

    public async Task UpdateAsync(ClientPackage pkg)
    {
        const string sql = """
            UPDATE ClientPackages
            SET    ClientId          = @ClientId,
                   PackageName       = @PackageName,
                   IsActive          = @IsActive,
                   EffectiveFrom     = @EffectiveFrom,
                   EffectiveTo       = @EffectiveTo,
                   FileType          = @FileType,
                   Delimiter         = @Delimiter,
                   HeaderRow         = @HeaderRow,
                   FileEncoding      = @FileEncoding,
                   FileNamePattern   = @FileNamePattern,
                   GpgDecryption     = @GpgDecryption,
                   SampleFilePath    = @SampleFilePath,
                   SheetNameInbound  = @SheetNameInbound,
                   PickupDays        = @PickupDays,
                   PickupTime        = @PickupTime,
                   PickupTimeZone    = @PickupTimeZone,
                   SftpInboundPath   = @SftpInboundPath,
                   SftpOutboundPath  = @SftpOutboundPath,
                   SftpHost          = @SftpHost,
                   SftpPort          = @SftpPort,
                   SftpUsername      = @SftpUsername,
                   SftpAuthType      = @SftpAuthType,
                   SftpPickupFolder  = @SftpPickupFolder,
                   SftpArchiveFolder = @SftpArchiveFolder,
                   SftpOutputFolder  = @SftpOutputFolder,
                   OutputFileName    = @OutputFileName,
                   OutputFormat      = @OutputFormat,
                   OutputSheetName   = @OutputSheetName
            WHERE  ClientPackageId = @ClientPackageId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, pkg);
    }

    public async Task SetDefaultAsync(int clientId, int clientPackageId)
    {
        // Clear any existing default for this client, then set the new one
        const string clearSql = """
            UPDATE ClientPackages
            SET    IsDefault = 0
            WHERE  ClientId = @ClientId
            """;
        const string setSql = """
            UPDATE ClientPackages
            SET    IsDefault = 1
            WHERE  ClientPackageId = @ClientPackageId
              AND  ClientId        = @ClientId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(clearSql, new { ClientId = clientId });
        await conn.ExecuteAsync(setSql, new { ClientPackageId = clientPackageId, ClientId = clientId });
    }

    public async Task SetActiveAsync(int clientPackageId, bool active)
    {
        const string sql = """
            UPDATE ClientPackages
            SET    IsActive = @Active
            WHERE  ClientPackageId = @ClientPackageId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { ClientPackageId = clientPackageId, Active = active });
    }
}
