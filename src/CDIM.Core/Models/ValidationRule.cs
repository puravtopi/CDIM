namespace CDIM.Core.Models;

public class ValidationRule
{
    public int      RuleId          { get; set; }
    public int      ClientPackageId { get; set; }
    public string   RuleName        { get; set; } = string.Empty;
    public string   Description     { get; set; } = string.Empty;
    public string   RuleKey         { get; set; } = string.Empty;
    /// <summary>
    /// One of: required | no_duplicate | formula | regex | range | date_format
    /// </summary>
    public string   RuleType        { get; set; } = "required";
    /// <summary>JSON blob holding type-specific config (field, pattern, expression, etc.).</summary>
    public string   RuleConfig      { get; set; } = "{}";
    public bool     IsActive        { get; set; } = true;
    public int?      SortOrder       { get; set; }
    public DateTime CreatedAt       { get; set; }
    public DateTime UpdatedAt       { get; set; }

    // ── New fields ────────────────────────────────────────────────────────
    /// <summary>Critical | Warning</summary>
    public string   Severity        { get; set; } = "Critical";
    /// <summary>ALL | ANY — how conditions in RuleConfig are combined</summary>
    public string   ConditionMode   { get; set; } = "ALL";
    /// <summary>Output column name this rule is attached to (optional)</summary>
    public string   AttachedTo      { get; set; } = string.Empty;
    /// <summary>Message displayed in reports when rule fails</summary>
    public string   ReportMessage   { get; set; } = string.Empty;

    // ── Populated by JOIN ─────────────────────────────────────────────────
    public string ClientName  { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
}
