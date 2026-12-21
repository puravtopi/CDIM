using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Data;
using Dapper;

namespace CDIM.Infrastructure.Services;

public class PackageHistoryService : IPackageHistoryService
{
    private readonly IDbConnectionFactory _db;

    public PackageHistoryService(IDbConnectionFactory db) => _db = db;

    public async Task LogAsync(int clientPackageId, string changedBy, string summary, string? details = null)
    {
        if (clientPackageId <= 0 || string.IsNullOrWhiteSpace(summary)) return;
        try
        {
            if (summary.Length > 1000) summary = summary[..1000];
            if (string.IsNullOrWhiteSpace(changedBy)) changedBy = "System";
            if (changedBy.Length > 150) changedBy = changedBy[..150];

            using var conn = await _db.CreateAsync();
            await conn.ExecuteAsync("""
                INSERT INTO PackageChangeHistory
                    (ClientPackageId, VersionNo, ChangedAt, ChangedBy, Summary, Details)
                SELECT @pkg, IFNULL(MAX(VersionNo), 0) + 1, @now, @by, @summary, @details
                FROM   PackageChangeHistory
                WHERE  ClientPackageId = @pkg
                """,
                new { pkg = clientPackageId, now = DateTime.Now, by = changedBy, summary, details });
        }
        catch
        {
            // History is an audit aid - it must never break the change being recorded.
        }
    }

    public async Task<IReadOnlyList<PackageChange>> GetAsync(int clientPackageId)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            var rows = await conn.QueryAsync<PackageChange>("""
                SELECT ChangeId, ClientPackageId, VersionNo, ChangedAt, ChangedBy, Summary, Details
                FROM   PackageChangeHistory
                WHERE  ClientPackageId = @clientPackageId
                ORDER  BY VersionNo DESC, ChangeId DESC
                """, new { clientPackageId });
            return rows.ToList();
        }
        catch
        {
            return new List<PackageChange>();   // table not created yet (script 012)
        }
    }
}
