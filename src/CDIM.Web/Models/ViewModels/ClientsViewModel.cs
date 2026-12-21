using System.ComponentModel.DataAnnotations;

namespace CDIM.Web.Models.ViewModels;

// ── List ───────────────────────────────────────────────────────────────────
public class ClientsListViewModel
{
    public List<ClientRow> Clients      { get; set; } = new();
    public string?         SearchQuery  { get; set; }
    public bool            ShowInactive { get; set; }
}

public class ClientRow
{
    public int     ClientId                { get; set; }
    public string  Name                   { get; set; } = string.Empty;
    public bool    IsActive               { get; set; }
    public DateTime CreatedAt             { get; set; }
    public string? DefaultPackageName      { get; set; }
    public string? DefaultSftpInboundPath  { get; set; }
    public string? DefaultSftpOutboundPath { get; set; }
    public int     PackageCount            { get; set; }
}

// ── Add Client ─────────────────────────────────────────────────────────────
public class AddClientViewModel
{
    [Required(ErrorMessage = "Client name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be 2–100 characters")]
    [Display(Name = "Client Name")]
    public string Name { get; set; } = string.Empty;

    //[Required(ErrorMessage = "Package name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Package name must be 2–100 characters")]
    [Display(Name = "Package Name")]
    public string PackageName { get; set; } = string.Empty;

    //[Required(ErrorMessage = "SFTP inbound path is required")]
    [Display(Name = "SFTP Inbound Path")]
    public string SftpInboundPath { get; set; } = string.Empty;

    //[Required(ErrorMessage = "SFTP outbound path is required")]
    [Display(Name = "SFTP Outbound Path")]
    public string SftpOutboundPath { get; set; } = string.Empty;
}

// ── Edit Client ────────────────────────────────────────────────────────────
public class EditClientViewModel
{
    public int ClientId { get; set; }

    [Required(ErrorMessage = "Client name is required")]
    [StringLength(100, MinimumLength = 2)]
    [Display(Name = "Client Name")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

// ── Packages List ──────────────────────────────────────────────────────────
public class ClientPackagesViewModel
{
    public int              ClientId          { get; set; }
    public string           ClientName        { get; set; } = string.Empty;
    public List<PackageRow> Packages          { get; set; } = new();

    // Split-panel: which package is selected and its loaded data
    public int?                          SelectedPackageId { get; set; }
    public PackageConfigDetailViewModel? SelectedConfig    { get; set; }
    public List<ValidationRuleRow>       SelectedRules     { get; set; } = new();
    public List<SourceFieldDto>          SourceFields      { get; set; } = new();
}

public class PackageRow
{
    public int    ClientPackageId  { get; set; }
    public int    ClientId         { get; set; }
    public string PackageName      { get; set; } = string.Empty;
    public string SftpInboundPath  { get; set; } = string.Empty;
    public string SftpOutboundPath { get; set; } = string.Empty;
    public bool   IsDefault        { get; set; }
    public bool   IsActive         { get; set; }
}

// ── Validation Rule row (for Packages split-panel) ─────────────────────────
public class ValidationRuleRow
{
    public int    RuleId        { get; set; }
    public string RuleName      { get; set; } = string.Empty;
    public string Description   { get; set; } = string.Empty;
    public string RuleKey       { get; set; } = string.Empty;
    public string RuleType      { get; set; } = "required";
    public string RuleConfig    { get; set; } = "{}";
    /// <summary>Human-readable one-liner built from RuleConfig JSON — set by controller.</summary>
    public string ConfigSummary { get; set; } = string.Empty;
    public bool   IsActive      { get; set; }
    public int    SortOrder     { get; set; }
}

// ── Source Field ───────────────────────────────────────────────────────────
public class SourceFieldDto
{
    public int     FieldId       { get; set; }
    public string  FieldName     { get; set; } = string.Empty;
    public string  DataType      { get; set; } = "String";
    public bool    IsRequired    { get; set; }
    public int?    MaxLength     { get; set; }
    public string? FormatPattern { get; set; }
    public int     SortOrder     { get; set; }
}

// ── Save All Source Fields (inline table) ─────────────────────────────────
public class SaveAllSourceFieldsViewModel
{
    public int ClientId        { get; set; }
    public int ClientPackageId { get; set; }
    public List<SourceFieldRowVm> Rows { get; set; } = new();
}

public class SourceFieldRowVm
{
    public int     FieldId       { get; set; }  // 0 = new row
    public string  FieldName     { get; set; } = string.Empty;
    public string  DataType      { get; set; } = "String";
    public bool    IsRequired    { get; set; }
    public int?    MaxLength     { get; set; }
    public string? FormatPattern { get; set; }
    public int     SortOrder     { get; set; }
}

// ── Add Validation Rule ────────────────────────────────────────────────────
public class AddValidationRuleViewModel
{
    public int    ClientId         { get; set; }
    public int    ClientPackageId  { get; set; }

    [Required(ErrorMessage = "Rule name is required")]
    [StringLength(200, MinimumLength = 3, ErrorMessage = "Name must be 3–200 characters")]
    [Display(Name = "Rule Name")]
    public string RuleName { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Description")]
    public string Description { get; set; } = string.Empty;

    // ── Rule Type ──────────────────────────────────────────────────────────
    [Required]
    [Display(Name = "Rule Type")]
    public string RuleType { get; set; } = "required";

    // ── Type-specific config fields (flattened for Razor binding) ──────────
    [Display(Name = "Target Field(s)")]
    public string? TargetField   { get; set; }  // required, no_duplicate, regex, range, date_format; comma-sep for formula

    [Display(Name = "Regex Pattern")]
    public string? Pattern       { get; set; }  // regex

    [Display(Name = "Expression")]
    public string? Expression    { get; set; }  // formula  e.g.  TotalPremium = EmployerPremium + EmployeePremium

    [Display(Name = "Tolerance")]
    public string? Tolerance     { get; set; }  // formula  e.g.  0.01

    [Display(Name = "Date Format")]
    public string? DateFormat    { get; set; }  // date_format  e.g.  MM/dd/yyyy

    [Display(Name = "Min Value")]
    public string? MinValue      { get; set; }  // range

    [Display(Name = "Max Value")]
    public string? MaxValue      { get; set; }  // range

    // ── conditional_required ──────────────────────────────────────────────────
    [Display(Name = "Condition Field")]
    public string? ConditionField { get; set; }  // the field whose value triggers the requirement

    [Display(Name = "Condition Value")]
    public string? ConditionValue { get; set; }  // the value that triggers it, e.g. "T"

    // ── allowed_values ────────────────────────────────────────────────────────
    [Display(Name = "Allowed Values (comma-separated)")]
    public string? AllowedValues  { get; set; }  // e.g. "A,T,I"

    [Display(Name = "Error Message (optional override)")]
    public string? CustomMessage { get; set; }  // all types
}

// ── Edit Validation Rule ───────────────────────────────────────────────────
public class EditValidationRuleViewModel
{
    public int    RuleId          { get; set; }
    public int    ClientId        { get; set; }
    public int    ClientPackageId { get; set; }

    [Required(ErrorMessage = "Rule name is required")]
    [StringLength(200, MinimumLength = 3)]
    [Display(Name = "Rule Name")]
    public string RuleName { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Description")]
    public string Description { get; set; } = string.Empty;

    // ── Rule Type ──────────────────────────────────────────────────────────
    [Required]
    [Display(Name = "Rule Type")]
    public string RuleType { get; set; } = "required";

    // ── Type-specific config fields ────────────────────────────────────────
    [Display(Name = "Target Field(s)")]
    public string? TargetField   { get; set; }

    [Display(Name = "Regex Pattern")]
    public string? Pattern       { get; set; }

    [Display(Name = "Expression")]
    public string? Expression    { get; set; }

    [Display(Name = "Tolerance")]
    public string? Tolerance     { get; set; }

    [Display(Name = "Date Format")]
    public string? DateFormat    { get; set; }

    [Display(Name = "Min Value")]
    public string? MinValue      { get; set; }

    [Display(Name = "Max Value")]
    public string? MaxValue      { get; set; }

    // ── conditional_required ──────────────────────────────────────────────────
    [Display(Name = "Condition Field")]
    public string? ConditionField { get; set; }

    [Display(Name = "Condition Value")]
    public string? ConditionValue { get; set; }

    // ── allowed_values ────────────────────────────────────────────────────────
    [Display(Name = "Allowed Values (comma-separated)")]
    public string? AllowedValues  { get; set; }

    [Display(Name = "Error Message (optional override)")]
    public string? CustomMessage { get; set; }
}

// ── Add Package ────────────────────────────────────────────────────────────
public class AddPackageViewModel
{
    public int    ClientId   { get; set; }
    public string ClientName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Package name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Package name must be 2–100 characters")]
    [Display(Name = "Package Name")]
    public string PackageName { get; set; } = string.Empty;

    [Required(ErrorMessage = "SFTP inbound path is required")]
    [Display(Name = "SFTP Inbound Path")]
    public string SftpInboundPath { get; set; } = string.Empty;

    [Required(ErrorMessage = "SFTP outbound path is required")]
    [Display(Name = "SFTP Outbound Path")]
    public string SftpOutboundPath { get; set; } = string.Empty;

    [Display(Name = "Set as default package")]
    public bool IsDefault { get; set; }
}

// ── Edit Package ───────────────────────────────────────────────────────────
public class EditPackageViewModel
{
    public int    ClientPackageId  { get; set; }
    public int    ClientId         { get; set; }
    public string ClientName       { get; set; } = string.Empty;

    [Required(ErrorMessage = "Package name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Package name must be 2–100 characters")]
    [Display(Name = "Package Name")]
    public string PackageName { get; set; } = string.Empty;

    [Required(ErrorMessage = "SFTP inbound path is required")]
    [Display(Name = "SFTP Inbound Path")]
    public string SftpInboundPath { get; set; } = string.Empty;

    [Required(ErrorMessage = "SFTP outbound path is required")]
    [Display(Name = "SFTP Outbound Path")]
    public string SftpOutboundPath { get; set; } = string.Empty;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}
