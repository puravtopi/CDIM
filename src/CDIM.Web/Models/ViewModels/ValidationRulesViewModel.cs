using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace CDIM.Web.Models.ViewModels;

public class ValidationRulesIndexViewModel
{
    public int    ClientPackageId { get; set; }
    public string PackageName     { get; set; } = string.Empty;
    public string ClientName      { get; set; } = string.Empty;

    public List<ValidationRuleRowViewModel> Rules { get; set; } = new();

    // For the edit panel
    public ValidationRuleEditViewModel? EditRule { get; set; }

    // Source columns available for condition dropdowns
    public List<string> SourceColumns { get; set; } = new();
}

public class ValidationRuleRowViewModel
{
    public int    RuleId        { get; set; }
    public string RuleKey       { get; set; } = string.Empty;
    public string RuleName      { get; set; } = string.Empty;
    public string Description   { get; set; } = string.Empty;
    public string RuleType      { get; set; } = string.Empty;
    public string Severity      { get; set; } = "Critical";
    public string AttachedTo    { get; set; } = string.Empty;
    public string ConditionMode { get; set; } = "ALL";
    public string RuleConfig    { get; set; } = "{}";
    public bool   IsActive      { get; set; }
    public int    SortOrder     { get; set; }
}

public class ValidationRuleEditViewModel
{
    public int    RuleId          { get; set; }
    public int    ClientPackageId { get; set; }
    public string RuleName        { get; set; } = string.Empty;

    [ValidateNever]
    public string Description   { get; set; } = string.Empty;
    public string RuleKey       { get; set; } = string.Empty;
    public string RuleType      { get; set; } = "Required";
    public string Severity      { get; set; } = "Critical";
    public string ConditionMode { get; set; } = "ALL";

    [ValidateNever]
    public string AttachedTo    { get; set; } = string.Empty;

    [ValidateNever]
    public string ReportMessage { get; set; } = string.Empty;

    [ValidateNever]
    public string RuleConfig    { get; set; } = "{}";
    public bool   IsActive      { get; set; } = true;
    public int? SortOrder { get; set; } = 0;

    public List<RuleConditionViewModel> Conditions { get; set; } = new();
}

public class RuleConditionViewModel
{
    [ValidateNever]
    public string SourceColumn { get; set; } = string.Empty;

    [ValidateNever]
    public string Operator     { get; set; } = "equals";

    [ValidateNever]
    public string ValueType    { get; set; } = "Value";

    [ValidateNever]
    public string Value        { get; set; } = string.Empty;
}
