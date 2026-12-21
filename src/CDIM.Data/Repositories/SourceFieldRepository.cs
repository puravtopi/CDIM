using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class SourceFieldRepository : ISourceFieldRepository
{
    private readonly IDbConnectionFactory _db;

    public SourceFieldRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<SourceField>> GetByPackageAsync(int clientPackageId)
    {
        const string sql = """
            SELECT FieldId, ClientPackageId, FieldName,
                   DataType, IsRequired, MaxLength, FormatPattern,
                   SortOrder, CreatedAt, UpdatedAt
            FROM   ClientPackageSourceFields
            WHERE  ClientPackageId = @ClientPackageId
            ORDER  BY SortOrder, FieldId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<SourceField>(sql, new { ClientPackageId = clientPackageId });
    }

    public async Task<int> CreateAsync(SourceField field)
    {
        const string sql = """
            INSERT INTO ClientPackageSourceFields
                (ClientPackageId, FieldName, DataType, IsRequired, MaxLength, FormatPattern, SortOrder)
            VALUES
                (@ClientPackageId, @FieldName, @DataType, @IsRequired, @MaxLength, @FormatPattern, @SortOrder);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, field);
    }

    public async Task UpdateAsync(SourceField field)
    {
        const string sql = """
            UPDATE ClientPackageSourceFields
            SET    FieldName     = @FieldName,
                   DataType      = @DataType,
                   IsRequired    = @IsRequired,
                   MaxLength     = @MaxLength,
                   FormatPattern = @FormatPattern,
                   SortOrder     = @SortOrder,
                   UpdatedAt     = CURRENT_TIMESTAMP
            WHERE  FieldId = @FieldId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, field);
    }

    public async Task DeleteAsync(int fieldId)
    {
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(
            "DELETE FROM ClientPackageSourceFields WHERE FieldId = @FieldId",
            new { FieldId = fieldId });
    }

    public async Task BulkInsertAsync(int clientPackageId, IEnumerable<string> fieldNames)
    {
        using var conn = await _db.CreateAsync();

        int baseOrder = await conn.ExecuteScalarAsync<int>(
            "SELECT COALESCE(MAX(SortOrder), 0) FROM ClientPackageSourceFields WHERE ClientPackageId = @ClientPackageId",
            new { ClientPackageId = clientPackageId });

        const string sql = """
            INSERT IGNORE INTO ClientPackageSourceFields
                (ClientPackageId, FieldName, DataType, IsRequired, MaxLength, FormatPattern, SortOrder)
            VALUES
                (@ClientPackageId, @FieldName, 'String', 0, NULL, NULL, @SortOrder)
            """;

        int next = baseOrder + 10;
        foreach (var name in fieldNames)
        {
            await conn.ExecuteAsync(sql, new
            {
                ClientPackageId = clientPackageId,
                FieldName       = name.Trim(),
                SortOrder       = next,
            });
            next += 10;
        }
    }
}
