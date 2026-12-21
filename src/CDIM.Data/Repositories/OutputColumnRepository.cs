using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class OutputColumnRepository : IOutputColumnRepository
{
    private readonly IDbConnectionFactory _db;

    public OutputColumnRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<OutputColumn>> GetByPackageAsync(int clientPackageId)
    {
        const string sql = """
            SELECT oc.OutputColumnId, oc.ClientPackageId, oc.SortOrder,
                   oc.OutputColumnName, oc.ColumnType, oc.SourceField,
                   oc.ConversionConfig, oc.IsActive, oc.CreatedAt, oc.UpdatedAt,
                   cp.PackageName, c.Name AS ClientName
            FROM   PackageOutputColumns oc
            JOIN   ClientPackages cp ON cp.ClientPackageId = oc.ClientPackageId
            JOIN   Clients        c  ON c.ClientId        = cp.ClientId
            WHERE  oc.ClientPackageId = @ClientPackageId
            ORDER  BY oc.SortOrder, oc.OutputColumnId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<OutputColumn>(sql, new { ClientPackageId = clientPackageId });
    }

    public async Task<OutputColumn?> GetByIdAsync(int outputColumnId)
    {
        const string sql = """
            SELECT oc.OutputColumnId, oc.ClientPackageId, oc.SortOrder,
                   oc.OutputColumnName, oc.ColumnType, oc.SourceField,
                   oc.ConversionConfig, oc.IsActive, oc.CreatedAt, oc.UpdatedAt,
                   cp.PackageName, c.Name AS ClientName
            FROM   PackageOutputColumns oc
            JOIN   ClientPackages cp ON cp.ClientPackageId = oc.ClientPackageId
            JOIN   Clients        c  ON c.ClientId        = cp.ClientId
            WHERE  oc.OutputColumnId = @OutputColumnId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<OutputColumn>(sql, new { OutputColumnId = outputColumnId });
    }

    public async Task<int> CreateAsync(OutputColumn column)
    {
        const string sql = """
            INSERT INTO PackageOutputColumns
                (ClientPackageId, SortOrder, OutputColumnName, ColumnType,
                 SourceField, ConversionConfig, IsActive)
            VALUES
                (@ClientPackageId, @SortOrder, @OutputColumnName, @ColumnType,
                 @SourceField, @ConversionConfig, @IsActive);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, column);
    }

    public async Task UpdateAsync(OutputColumn column)
    {
        const string sql = """
            UPDATE PackageOutputColumns
            SET    OutputColumnName = @OutputColumnName,
                   ColumnType       = @ColumnType,
                   SourceField      = @SourceField,
                   ConversionConfig = @ConversionConfig,
                   IsActive         = @IsActive,
                   UpdatedAt        = CURRENT_TIMESTAMP
            WHERE  OutputColumnId = @OutputColumnId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, column);
    }

    public async Task DeleteAsync(int outputColumnId)
    {
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(
            "DELETE FROM PackageOutputColumns WHERE OutputColumnId = @OutputColumnId",
            new { OutputColumnId = outputColumnId });
    }

    public async Task ReorderAsync(int clientPackageId, IEnumerable<int> orderedIds)
    {
        const string sql = """
            UPDATE PackageOutputColumns
            SET    SortOrder = @SortOrder,
                   UpdatedAt = CURRENT_TIMESTAMP
            WHERE  OutputColumnId   = @OutputColumnId
              AND  ClientPackageId  = @ClientPackageId
            """;
        using var conn = await _db.CreateAsync();
        int sort = 0;
        foreach (var id in orderedIds)
        {
            await conn.ExecuteAsync(sql, new
            {
                SortOrder       = sort * 10,
                OutputColumnId  = id,
                ClientPackageId = clientPackageId
            });
            sort++;
        }
    }

    public async Task<int> CountByPackageAsync(int clientPackageId)
    {
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM PackageOutputColumns WHERE ClientPackageId = @ClientPackageId AND IsActive = 1",
            new { ClientPackageId = clientPackageId });
    }

    // ── Lookup tables ─────────────────────────────────────────────────────
    public async Task<IEnumerable<LookupTable>> GetLookupTablesAsync(int clientPackageId)
    {
        const string sql = """
            SELECT lt.LookupTableId, lt.ClientPackageId, lt.TableName, lt.CreatedAt, lt.UpdatedAt,
                   (SELECT COUNT(*) FROM LookupTableValues v WHERE v.LookupTableId = lt.LookupTableId) AS ValueCount
            FROM   LookupTables lt
            WHERE  lt.ClientPackageId = @ClientPackageId
            ORDER  BY lt.TableName
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<LookupTable>(sql, new { ClientPackageId = clientPackageId });
    }

    public async Task<LookupTable?> GetLookupTableAsync(int clientPackageId, int lookupTableId)
    {
        using var conn = await _db.CreateAsync();
        var table = await conn.QuerySingleOrDefaultAsync<LookupTable>("""
            SELECT LookupTableId, ClientPackageId, TableName, CreatedAt, UpdatedAt
            FROM   LookupTables
            WHERE  LookupTableId = @LookupTableId AND ClientPackageId = @ClientPackageId
            """, new { LookupTableId = lookupTableId, ClientPackageId = clientPackageId });
        if (table is null) return null;

        var values = await conn.QueryAsync<LookupTableValue>("""
            SELECT LookupTableValueId, LookupTableId, FileValue, OutputValue, SortOrder
            FROM   LookupTableValues
            WHERE  LookupTableId = @LookupTableId
            ORDER  BY SortOrder, LookupTableValueId
            """, new { LookupTableId = lookupTableId });
        table.Values = values.ToList();
        table.ValueCount = table.Values.Count;
        return table;
    }

    public async Task<int> SaveLookupTableAsync(LookupTable table)
    {
        using var conn = await _db.CreateAsync();
        if (conn.State != System.Data.ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();

        var id = table.LookupTableId;
        if (id == 0)
        {
            id = await conn.ExecuteScalarAsync<int>("""
                INSERT INTO LookupTables (ClientPackageId, TableName)
                VALUES (@ClientPackageId, @TableName);
                SELECT LAST_INSERT_ID();
                """, table, tx);
        }
        else
        {
            await conn.ExecuteAsync("""
                UPDATE LookupTables
                SET    TableName = @TableName, UpdatedAt = CURRENT_TIMESTAMP
                WHERE  LookupTableId = @LookupTableId AND ClientPackageId = @ClientPackageId
                """, table, tx);
            await conn.ExecuteAsync("DELETE FROM LookupTableValues WHERE LookupTableId = @Id", new { Id = id }, tx);
        }

        var sort = 0;
        foreach (var v in table.Values)
        {
            await conn.ExecuteAsync("""
                INSERT INTO LookupTableValues (LookupTableId, FileValue, OutputValue, SortOrder)
                VALUES (@LookupTableId, @FileValue, @OutputValue, @SortOrder)
                """, new { LookupTableId = id, v.FileValue, v.OutputValue, SortOrder = sort++ }, tx);
        }

        tx.Commit();
        return id;
    }
}
