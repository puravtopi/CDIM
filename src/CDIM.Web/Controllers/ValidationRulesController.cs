using System.Text.Json;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace CDIM.Web.Controllers;

[Microsoft.AspNetCore.Authorization.Authorize(Roles = UserRoles.PackageConfigViewAccess)]   // Admin, PackageManager edit; Viewer view only
[CDIM.Web.Filters.ViewOnlyForViewer]
public class ValidationRulesController : Controller
{
    private readonly IValidationRuleService _ruleService;
    private readonly ISourceFieldService _fieldService;
    private readonly IClientPackageService _packageService;

    public ValidationRulesController(
        IValidationRuleService ruleService,
        ISourceFieldService fieldService,
        IClientPackageService packageService)
    {
        _ruleService = ruleService;
        _fieldService = fieldService;
        _packageService = packageService;
    }

    // GET /ValidationRules?clientPackageId=5
    // When called via AJAX (X-Requested-With: XMLHttpRequest) returns partial (no layout)
    // so it can be embedded inside the PackageConfig tab panel.
    public async Task<IActionResult> Index(int clientPackageId)
    {
        var rules = await _ruleService.GetRulesAsync(clientPackageId);
        var pkg = await _packageService.GetPackageAsync(clientPackageId);
        var fields = await _fieldService.GetFieldsAsync(clientPackageId);

        var vm = new ValidationRulesIndexViewModel
        {
            ClientPackageId = clientPackageId,
            PackageName = pkg?.PackageName ?? string.Empty,
            ClientName = pkg?.ClientName ?? string.Empty,
            SourceColumns = fields.Select(f => f.FieldName).ToList(),
            Rules = rules.Select(MapToRow).ToList()
        };

        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return PartialView(vm);

        return View(vm);
    }

    // POST /ValidationRules/Save
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(ValidationRuleEditViewModel vm)
    {
        if (!ModelState.IsValid)
        {
        //    var errors = ModelState
        //.Where(x => x.Value.Errors.Count > 0)
        //.Select(x => new
        //{
        //    Field = x.Key,
        //    Messages = x.Value.Errors.Select(e =>
        //        !string.IsNullOrEmpty(e.ErrorMessage)
        //            ? e.ErrorMessage
        //            : e.Exception?.Message) // Handles JSON/binding exceptions
        //})
        //.ToList();
            return BadRequest(ModelState);
        }

        // Build RuleConfig JSON from conditions
        var config = new
        {
            conditions = vm.Conditions.Select(c => new
            {
                column = c.SourceColumn,
                @operator = c.Operator,
                valueType = c.ValueType,
                value = c.Value
            })
        };
        string ruleConfig = JsonSerializer.Serialize(config);


        string AttachedTo = "";

        if (vm.Conditions.Count > 0)
            AttachedTo = vm.Conditions[0].SourceColumn;

        var rule = new ValidationRule
        {
            RuleId = vm.RuleId,
            ClientPackageId = vm.ClientPackageId,
            RuleName = vm.RuleName,
            Description = vm.Description,
            RuleKey = vm.RuleKey,
            RuleType = vm.RuleType,
            Severity = vm.Severity,
            ConditionMode = vm.ConditionMode,
            AttachedTo = AttachedTo,
            ReportMessage = vm.ReportMessage,
            RuleConfig = ruleConfig,
            IsActive = vm.IsActive,
            SortOrder = vm.SortOrder
        };

        if (vm.RuleId == 0)
            await _ruleService.AddRuleAsync(rule);
        else
            await _ruleService.UpdateRuleAsync(rule);

        return RedirectToAction(nameof(Index), new { clientPackageId = vm.ClientPackageId });
    }

    // POST /ValidationRules/SetActive
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int ruleId, bool active, int clientPackageId)
    {
        await _ruleService.SetActiveAsync(ruleId, active);
        return RedirectToAction(nameof(Index), new { clientPackageId });
    }

    // POST /ValidationRules/Delete
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int ruleId, int clientPackageId)
    {
        await _ruleService.DeleteRuleAsync(ruleId);
        return RedirectToAction(nameof(Index), new { clientPackageId });
    }

    // GET /ValidationRules/RulesList?clientPackageId=5  (partial list refresh via AJAX)
    public async Task<IActionResult> RulesList(int clientPackageId)
    {
        var rules = await _ruleService.GetRulesAsync(clientPackageId);
        var pkg = await _packageService.GetPackageAsync(clientPackageId);
        var fields = await _fieldService.GetFieldsAsync(clientPackageId);

        var vm = new ValidationRulesIndexViewModel
        {
            ClientPackageId = clientPackageId,
            PackageName = pkg?.PackageName ?? string.Empty,
            ClientName = pkg?.ClientName ?? string.Empty,
            SourceColumns = fields.Select(f => f.FieldName).ToList(),
            Rules = rules.Select(MapToRow).ToList()
        };

        return PartialView("_RulesList", vm);
    }

    // GET /ValidationRules/Edit?ruleId=3  (partial panel via AJAX)
    public async Task<IActionResult> Edit(int ruleId)
    {
        var rule = await _ruleService.GetRuleAsync(ruleId);
        if (rule == null) return NotFound();

        var editVm = MapToEditViewModel(rule);
        return PartialView("_EditRule", editVm);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static ValidationRuleRowViewModel MapToRow(ValidationRule r) => new()
    {
        RuleId = r.RuleId,
        RuleKey = r.RuleKey,
        RuleName = r.RuleName,
        Description = r.Description,
        RuleType = r.RuleType,
        Severity = r.Severity,
        AttachedTo = r.AttachedTo,
        ConditionMode = r.ConditionMode,
        RuleConfig = r.RuleConfig,
        IsActive = r.IsActive,
        SortOrder = r.SortOrder.HasValue ? r.SortOrder.Value : 0
    };

    private static ValidationRuleEditViewModel MapToEditViewModel(ValidationRule r)
    {
        var vm = new ValidationRuleEditViewModel
        {
            RuleId = r.RuleId,
            ClientPackageId = r.ClientPackageId,
            RuleName = r.RuleName,
            Description = r.Description,
            RuleKey = r.RuleKey,
            RuleType = r.RuleType,
            Severity = r.Severity,
            ConditionMode = r.ConditionMode,
            AttachedTo = r.AttachedTo,
            ReportMessage = r.ReportMessage,
            RuleConfig = r.RuleConfig,
            IsActive = r.IsActive,
            SortOrder = r.SortOrder.HasValue ? r.SortOrder.Value : 0
        };

        // Parse conditions from RuleConfig JSON
        try
        {
            using var doc = JsonDocument.Parse(r.RuleConfig);
            if (doc.RootElement.TryGetProperty("conditions", out var conds))
            {
                foreach (var c in conds.EnumerateArray())
                {
                    vm.Conditions.Add(new RuleConditionViewModel
                    {
                        SourceColumn = c.TryGetProperty("column", out var col) ? col.GetString() ?? "" : "",
                        Operator = c.TryGetProperty("operator", out var op) ? op.GetString() ?? "equals" : "equals",
                        ValueType = c.TryGetProperty("valueType", out var vt) ? vt.GetString() ?? "Value" : "Value",
                        Value = c.TryGetProperty("value", out var val) ? val.GetString() ?? "" : ""
                    });
                }
            }
        }
        catch { /* ignore malformed JSON */ }

        if (!vm.Conditions.Any())
            vm.Conditions.Add(new RuleConditionViewModel());

        return vm;
    }
}
