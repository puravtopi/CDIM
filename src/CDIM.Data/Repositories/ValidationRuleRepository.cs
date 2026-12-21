using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Models;
using Dapper;

namespace CDIM.Data.Repositories;

public class ValidationRuleRepository : IValidationRuleRepository
{
    private readonly IDbConnectionFactory _db;

    public ValidationRuleRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<ValidationRule>> GetByPackageAsync(int clientPackageId)
    {
        const string sql = """
            SELECT vr.RuleId, vr.ClientPackageId, vr.RuleName, vr.Description,
                   vr.RuleKey, vr.RuleType, vr.RuleConfig,
                   vr.IsActive, vr.SortOrder, vr.CreatedAt, vr.UpdatedAt,
                   vr.Severity, vr.ConditionMode, vr.AttachedTo, vr.ReportMessage,
                   cp.PackageName, c.Name AS ClientName
            FROM   PackageValidationRules vr
            JOIN   ClientPackages cp ON cp.ClientPackageId = vr.ClientPackageId
            JOIN   Clients        c  ON c.ClientId        = cp.ClientId
            WHERE  vr.ClientPackageId = @ClientPackageId
            ORDER  BY vr.SortOrder, vr.RuleId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QueryAsync<ValidationRule>(sql, new { ClientPackageId = clientPackageId });
    }

    public async Task<ValidationRule?> GetByIdAsync(int ruleId)
    {
        const string sql = """
            SELECT vr.RuleId, vr.ClientPackageId, vr.RuleName, vr.Description,
                   vr.RuleKey, vr.RuleType, vr.RuleConfig,
                   vr.IsActive, vr.SortOrder, vr.CreatedAt, vr.UpdatedAt,
                   vr.Severity, vr.ConditionMode, vr.AttachedTo, vr.ReportMessage,
                   cp.PackageName, c.Name AS ClientName
            FROM   PackageValidationRules vr
            JOIN   ClientPackages cp ON cp.ClientPackageId = vr.ClientPackageId
            JOIN   Clients        c  ON c.ClientId        = cp.ClientId
            WHERE  vr.RuleId = @RuleId
            """;
        using var conn = await _db.CreateAsync();
        return await conn.QuerySingleOrDefaultAsync<ValidationRule>(sql, new { RuleId = ruleId });
    }

    public async Task<int> CreateAsync(ValidationRule rule)
    {
        const string sql = """
            INSERT INTO PackageValidationRules
                (ClientPackageId, RuleName, Description, RuleKey,
                 RuleType, RuleConfig, IsActive, SortOrder,
                 Severity, ConditionMode, AttachedTo, ReportMessage)
            VALUES
                (@ClientPackageId, @RuleName, @Description, @RuleKey,
                 @RuleType, @RuleConfig, @IsActive, @SortOrder,
                 @Severity, @ConditionMode, @AttachedTo, @ReportMessage);
            SELECT LAST_INSERT_ID();
            """;
        using var conn = await _db.CreateAsync();
        return await conn.ExecuteScalarAsync<int>(sql, rule);
    }

    public async Task UpdateAsync(ValidationRule rule)
    {
        const string sql = """
            UPDATE PackageValidationRules
            SET    RuleName       = @RuleName,
                   Description    = @Description,
                   RuleType       = @RuleType,
                   RuleConfig     = @RuleConfig,
                   Severity       = @Severity,
                   ConditionMode  = @ConditionMode,
                   AttachedTo     = @AttachedTo,
                   ReportMessage  = @ReportMessage,
                   RuleKey        = @RuleKey,  
                   UpdatedAt      = CURRENT_TIMESTAMP
            WHERE  RuleId = @RuleId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, rule);
    }

    public async Task SetActiveAsync(int ruleId, bool active)
    {
        const string sql = """
            UPDATE PackageValidationRules
            SET    IsActive  = @Active,
                   UpdatedAt = CURRENT_TIMESTAMP
            WHERE  RuleId = @RuleId
            """;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(sql, new { RuleId = ruleId, Active = active });
    }

    public async Task DeleteAsync(int ruleId)
    {
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync(
            "DELETE FROM PackageValidationRules WHERE RuleId = @RuleId",
            new { RuleId = ruleId });
    }

    public async Task SeedDefaultsAsync(int clientPackageId)
    {
        var defaults = new[]
        {
            new { RuleName = "Required Fields Check",
                  Description = "Specified fields must not be empty for every row",
                  RuleKey  = "required_fields",
                  RuleType = "required",
                  RuleConfig = """{"field":"MemberID,LastName,FirstName","message":"Required fields must not be empty"}""",
                  IsActive = true,  SortOrder = 10 },

            new { RuleName = "No Duplicate Member ID",
                  Description = "MemberID must be unique within the file",
                  RuleKey  = "no_duplicate_member_id",
                  RuleType = "no_duplicate",
                  RuleConfig = """{"field":"MemberID","message":"Duplicate MemberID found in file"}""",
                  IsActive = true,  SortOrder = 20 },

            new { RuleName = "No Duplicate SSN",
                  Description = "Social Security Number must be unique within the file",
                  RuleKey  = "no_duplicate_ssn",
                  RuleType = "no_duplicate",
                  RuleConfig = """{"field":"SSN","message":"Duplicate SSN found in file"}""",
                  IsActive = true,  SortOrder = 30 },

            new { RuleName = "Valid Date of Birth",
                  Description = "DateOfBirth must match the expected date format",
                  RuleKey  = "valid_date_of_birth",
                  RuleType = "date_format",
                  RuleConfig = """{"field":"DateOfBirth","format":"MM/dd/yyyy","message":"DateOfBirth must be MM/dd/yyyy"}""",
                  IsActive = true,  SortOrder = 40 },

            new { RuleName = "Valid Status Code",
                  Description = "Status field must be one of the allowed values",
                  RuleKey  = "valid_status_code",
                  RuleType = "regex",
                  RuleConfig = """{"field":"Status","pattern":"^(A|I|T|C|S)$","message":"Status must be A, I, T, C or S"}""",
                  IsActive = true,  SortOrder = 50 },

            new { RuleName = "SSN Format",
                  Description = "SSN must match the standard 9-digit format",
                  RuleKey  = "ssn_format",
                  RuleType = "regex",
                  RuleConfig = """{"field":"SSN","pattern":"^\\d{9}$","message":"SSN must be exactly 9 digits"}""",
                  IsActive = true,  SortOrder = 60 },

            new { RuleName = "Premium Calculation Check",
                  Description = "Total premium must equal employer premium plus employee premium",
                  RuleKey  = "premium_calculation",
                  RuleType = "formula",
                  RuleConfig = """{"fields":"TotalPremium,EmployerPremium,EmployeePremium","expression":"TotalPremium = EmployerPremium + EmployeePremium","tolerance":"0.01","message":"Premium totals do not balance"}""",
                  IsActive = false, SortOrder = 70 },
        };

        const string sql = """
            INSERT IGNORE INTO PackageValidationRules
                (ClientPackageId, RuleName, Description, RuleKey,
                 RuleType, RuleConfig, IsActive, SortOrder)
            VALUES
                (@ClientPackageId, @RuleName, @Description, @RuleKey,
                 @RuleType, @RuleConfig, @IsActive, @SortOrder)
            """;

        using var conn = await _db.CreateAsync();
        foreach (var r in defaults)
        {
            await conn.ExecuteAsync(sql, new
            {
                ClientPackageId = clientPackageId,
                r.RuleName, r.Description, r.RuleKey,
                r.RuleType, r.RuleConfig, r.IsActive, r.SortOrder
            });
        }
    }
}
