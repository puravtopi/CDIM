using System.ComponentModel.DataAnnotations;

namespace CDIM.Web.Models.ViewModels;

// ── Step 1 — Select Client ───────────────────────────────
public class SelectClientViewModel
{
    public List<ClientOption> Clients { get; set; } = new();

    [Required(ErrorMessage = "Please select a client")]
    public int SelectedClientId { get; set; }

    [Required(ErrorMessage = "Please select a package")]
    public int SelectedPackageId { get; set; }

    /// <summary>Packages for the currently selected client (populated via AJAX).</summary>
    public List<PackageOption> Packages { get; set; } = new();
}

public class ClientOption
{
    public int    ClientId    { get; set; }
    public string Name        { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public string SftpPath    { get; set; } = string.Empty;
    public string Emoji       { get; set; } = "📁";
}

public class PackageOption
{
    public int    PackageId   { get; set; }
    public string PackageName { get; set; } = string.Empty;
    public bool   IsDefault   { get; set; }
}

// ── Step 2 — Upload ──────────────────────────────────────
public class UploadViewModel
{
    public int    ClientId    { get; set; }
    public int    PackageId   { get; set; }
    public string ClientName  { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select a file")]
    public IFormFile? File { get; set; }

    public List<RecentRun> RecentRuns { get; set; } = new();
}

public class RecentRun
{
    public string   FileName  { get; set; } = string.Empty;
    public int      Records   { get; set; }
    public string   Status    { get; set; } = string.Empty;
}

// ── Step 3 — Validate ────────────────────────────────────
public class ValidateViewModel
{
    public int    FileRunId   { get; set; }
    public string FileName    { get; set; } = string.Empty;
    public string ClientName  { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public int RecordCount { get; set; }
    public int    ValidRecords{ get; set; }
    public int    ErrorCount  { get; set; }
    public int    WarningCount{ get; set; }
    public bool   IsComplete  { get; set; } = true;

    public List<ValidationRuleResult> Rules { get; set; } = new();
}

public class ValidationRuleResult
{
    public string RuleCode   { get; set; } = string.Empty;
    public string RuleName   { get; set; } = string.Empty;
    public string Description{ get; set; } = string.Empty;
    public string Status     { get; set; } = "Pass";   // Pass | Fail | Warning
    public int    FailCount  { get; set; }
}

// ── Step 4 — Review & Submit ─────────────────────────────
public class ReviewSubmitViewModel
{
    public int    FileRunId          { get; set; }
    public string FileName           { get; set; } = string.Empty;
    public string ClientName         { get; set; } = string.Empty;
    public string PackageName        { get; set; } = string.Empty;
    public int    TotalRecords       { get; set; }
    public int    ValidRecords       { get; set; }
    public int    ErrorCount         { get; set; }
    public int    WarningCount       { get; set; }
    public bool   CanSubmit          { get; set; }
    public string OutputPreview      { get; set; } = string.Empty;
    public string ScrubbedFileName   { get; set; } = string.Empty;
    public string ErrorFileName      { get; set; } = string.Empty;
}
