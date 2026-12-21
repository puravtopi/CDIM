using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class ApprovalRepository : IApprovalRepository
{
    private readonly IDbConnectionFactory _db;

    public ApprovalRepository(IDbConnectionFactory db) => _db = db;

    public async Task<ApprovalRecord?> GetByFileRunIdAsync(int fileRunId)
    {
        const string sql = """
            SELECT ApprovalId, FileRunId, ReviewedBy, Decision, RejectReason, ReviewedAt, CreatedAt
            FROM   ApprovalRecords
            WHERE  FileRunId = @FileRunId
            ORDER  BY CreatedAt DESC
            LIMIT  1
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<ApprovalRecord>(sql, new { FileRunId = fileRunId });
    }

    public async Task<int> CreateAsync(ApprovalRecord record)
    {
        const string sql = """
            INSERT INTO ApprovalRecords (FileRunId, CreatedAt)
            VALUES (@FileRunId, NOW());
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, record);
    }

    public async Task RecordDecisionAsync(int fileRunId, string decision, string reviewedBy, string? rejectReason)
    {
        const string sql = """
            UPDATE ApprovalRecords
            SET    Decision     = @Decision,
                   ReviewedBy   = @ReviewedBy,
                   RejectReason = @RejectReason,
                   ReviewedAt   = NOW()
            WHERE  FileRunId = @FileRunId
              AND  Decision IS NULL
            ORDER  BY CreatedAt DESC
            LIMIT  1
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new
        {
            FileRunId    = fileRunId,
            Decision     = decision,
            ReviewedBy   = reviewedBy,
            RejectReason = rejectReason
        });
    }
}
