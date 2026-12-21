using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class FileRunRepository : IFileRunRepository
{
    private readonly IDbConnectionFactory _db;

    public FileRunRepository(IDbConnectionFactory db) => _db = db;

    public async Task<FileRun?> GetByIdAsync(int fileRunId)
    {
        const string sql = """
            SELECT fr.FileRunId, fr.ClientId, fr.FileName, fr.OriginalFileName,
                   fr.RecordCount, fr.ValidRecords, fr.ErrorCount, fr.WarningCount,
                   fr.Status, fr.OutputFilePath, fr.UploadedBy, fr.UploadedAt, fr.ProcessedAt,
                   fr.ClientPackageId, cp.PackageName AS PackageName,
                   c.Name AS ClientName
            FROM   FileRuns fr
            INNER  JOIN Clients c ON c.ClientId = fr.ClientId
            LEFT   JOIN ClientPackages cp ON cp.ClientPackageId = fr.ClientPackageId
            WHERE  fr.FileRunId = @FileRunId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<FileRun>(sql, new { FileRunId = fileRunId });
    }

    public async Task<IEnumerable<FileRun>> GetByClientAsync(int clientId, int take = 10)
    {
        const string sql = """
            SELECT fr.FileRunId, fr.ClientId, fr.FileName, fr.OriginalFileName,
                   fr.RecordCount, fr.ValidRecords, fr.ErrorCount, fr.WarningCount,
                   fr.Status, fr.UploadedBy, fr.UploadedAt, fr.ProcessedAt,
                   c.Name AS ClientName
            FROM   FileRuns fr
            INNER  JOIN Clients c ON c.ClientId = fr.ClientId
            WHERE  fr.ClientId = @ClientId
            ORDER  BY fr.UploadedAt DESC
            LIMIT  @Take
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<FileRun>(sql, new { ClientId = clientId, Take = take });
    }

    public async Task<IEnumerable<FileRun>> GetRecentAsync(int take = 20)
    {
        const string sql = """
            SELECT fr.FileRunId, fr.ClientId, fr.FileName, fr.OriginalFileName,
                   fr.RecordCount, fr.ValidRecords, fr.ErrorCount, fr.WarningCount,
                   fr.Status, fr.UploadedBy, fr.UploadedAt, fr.ProcessedAt,
                   c.Name AS ClientName
            FROM   FileRuns fr
            INNER  JOIN Clients c ON c.ClientId = fr.ClientId
            ORDER  BY fr.UploadedAt DESC
            LIMIT  @Take
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<FileRun>(sql, new { Take = take });
    }

    public async Task<IEnumerable<FileRun>> GetPendingApprovalAsync()
    {
        const string sql = """
            SELECT fr.FileRunId, fr.ClientId, fr.FileName, fr.OriginalFileName,
                   fr.RecordCount, fr.ValidRecords, fr.ErrorCount, fr.WarningCount,
                   fr.Status, fr.UploadedBy, fr.UploadedAt, fr.ProcessedAt,
                   c.Name AS ClientName
            FROM   FileRuns fr
            INNER  JOIN Clients c ON c.ClientId = fr.ClientId
            WHERE  fr.Status = 'PendingApproval'
            ORDER  BY fr.UploadedAt ASC
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<FileRun>(sql);
    }

    public async Task<int> CreateAsync(FileRun fileRun)
    {
        const string sql = """
            INSERT INTO FileRuns
                (ClientId, FileName, OriginalFileName, RecordCount, ValidRecords,
                 ErrorCount, WarningCount, Status, UploadedBy, UploadedAt, ClientPackageId)
            VALUES
                (@ClientId, @FileName, @OriginalFileName, @RecordCount, @ValidRecords,
                 @ErrorCount, @WarningCount, @Status, @UploadedBy, @UploadedAt, @ClientPackageId);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, fileRun);
    }

    public async Task UpdateStatusAsync(int fileRunId, string status,
        int? recordCount = null, int? validRecords = null,
        int? errorCount = null, int? warningCount = null)
    {
        const string sql = """
            UPDATE FileRuns
            SET    Status        = @Status,
                   RecordCount   = COALESCE(@RecordCount,  RecordCount),
                   ValidRecords  = COALESCE(@ValidRecords, ValidRecords),
                   ErrorCount    = COALESCE(@ErrorCount,   ErrorCount),
                   WarningCount  = COALESCE(@WarningCount, WarningCount),
                   ProcessedAt   = CASE WHEN @Status IN ('Delivered','Rejected','Failed')
                                        THEN NOW() ELSE ProcessedAt END
            WHERE  FileRunId = @FileRunId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new
        {
            FileRunId    = fileRunId,
            Status       = status,
            RecordCount  = recordCount,
            ValidRecords = validRecords,
            ErrorCount   = errorCount,
            WarningCount = warningCount
        });
    }

    public async Task SetOutputFilePathAsync(int fileRunId, string path)
    {
        const string sql = "UPDATE FileRuns SET OutputFilePath = @Path WHERE FileRunId = @FileRunId";
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { FileRunId = fileRunId, Path = path });
    }

    public async Task<IEnumerable<ValidationError>> GetErrorsAsync(int fileRunId)
    {
        const string sql = """
            SELECT ErrorId, FileRunId, RowNumber, Severity, FieldName, Message, Detail, RuleCode
            FROM   ValidationErrors
            WHERE  FileRunId = @FileRunId
            ORDER  BY RowNumber, Severity
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<ValidationError>(sql, new { FileRunId = fileRunId });
    }

    public async Task BulkInsertErrorsAsync(int fileRunId, IEnumerable<ValidationError> errors)
    {
        const string sql = """
            INSERT INTO ValidationErrors (FileRunId, RowNumber, Severity, FieldName, Message, Detail, RuleCode)
            VALUES (@FileRunId, @RowNumber, @Severity, @FieldName, @Message, @Detail, @RuleCode)
            """;
        using var conn = await _db.CreateAsync();
        // Dapper executes one INSERT per object; for large batches swap in MySqlBulkCopy
        await conn.ExecuteAsync(sql, errors.Select(e => new
        {
            FileRunId  = fileRunId,
            e.RowNumber,
            e.Severity,
            e.FieldName,
            e.Message,
            e.Detail,
            e.RuleCode
        }));
    }
}
