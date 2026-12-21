using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Repositories;

public interface IValidationRuleRepository
{
    Task<IEnumerable<ValidationRule>> GetByPackageAsync(int clientPackageId);
    Task<ValidationRule?>             GetByIdAsync(int ruleId);
    Task<int>                         CreateAsync(ValidationRule rule);
    Task                              UpdateAsync(ValidationRule rule);
    Task                              SetActiveAsync(int ruleId, bool active);
    Task                              DeleteAsync(int ruleId);
    Task                              SeedDefaultsAsync(int clientPackageId);
}
