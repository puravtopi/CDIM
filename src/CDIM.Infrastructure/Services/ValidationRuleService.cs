using CDIM.Core.Interfaces.Repositories;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;

namespace CDIM.Infrastructure.Services;

public class ValidationRuleService : IValidationRuleService
{
    private readonly IValidationRuleRepository _repo;

    public ValidationRuleService(IValidationRuleRepository repo) => _repo = repo;

    public Task<IEnumerable<ValidationRule>> GetRulesAsync(int clientPackageId)
        => _repo.GetByPackageAsync(clientPackageId);

    public Task<ValidationRule?> GetRuleAsync(int ruleId)
        => _repo.GetByIdAsync(ruleId);

    public async Task<int> AddRuleAsync(ValidationRule rule)
    {
        // Derive a RuleKey from the name if not supplied
        if (string.IsNullOrWhiteSpace(rule.RuleKey))
            rule.RuleKey = ToRuleKey(rule.RuleName);

        return await _repo.CreateAsync(rule);
    }

    public Task UpdateRuleAsync(ValidationRule rule)
        => _repo.UpdateAsync(rule);

    public Task SetActiveAsync(int ruleId, bool active)
        => _repo.SetActiveAsync(ruleId, active);

    public Task DeleteRuleAsync(int ruleId)
        => _repo.DeleteAsync(ruleId);

    public Task SeedDefaultRulesAsync(int clientPackageId)
        => _repo.SeedDefaultsAsync(clientPackageId);

    // ── helpers ───────────────────────────────────────────────────────────
    private static string ToRuleKey(string name)
    {
        // "Require SSN for Active Records" → "require_ssn_for_active_records"
        return string.Concat(
            name.ToLowerInvariant()
                .Replace(' ', '_')
                .Where(c => char.IsLetterOrDigit(c) || c == '_'));
    }
}
