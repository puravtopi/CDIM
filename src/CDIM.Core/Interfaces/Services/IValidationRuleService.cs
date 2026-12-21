using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IValidationRuleService
{
    Task<IEnumerable<ValidationRule>> GetRulesAsync(int clientPackageId);
    Task<ValidationRule?>             GetRuleAsync(int ruleId);
    Task<int>                         AddRuleAsync(ValidationRule rule);
    Task                              UpdateRuleAsync(ValidationRule rule);
    Task                              SetActiveAsync(int ruleId, bool active);
    Task                              DeleteRuleAsync(int ruleId);
    /// <summary>Seeds the 7 standard validation rules for a newly created package.</summary>
    Task                              SeedDefaultRulesAsync(int clientPackageId);
}
