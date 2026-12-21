using System.ComponentModel.DataAnnotations;

namespace CDIM.Web.Models.ViewModels;

public class PackageConfigListViewModel
{
    public List<PackageConfigSummary> Packages { get; set; } = new();
    public int ActiveClientId { get; set; }
}

// ── Package List (all-clients overview) ──────────────────────────────────────
public class PackageListViewModel
{
    public List<PackageListItem> Items        { get; set; } = new();
    public List<string>          AllClients   { get; set; } = new();
    public int                   TotalActive  { get; set; }
    public int                   TotalInactive{ get; set; }
    public string                FilterClient { get; set; } = "All clients";
    public string                FilterStatus { get; set; } = "Active";
    public string                Search       { get; set; } = string.Empty;
}

public class PackageListItem
{
    public int      PackageId          { get; set; }
    public int      ClientId           { get; set; }
    public string   ClientName         { get; set; } = string.Empty;
    public string   PackageName        { get; set; } = string.Empty;
    public string   Version            { get; set; } = string.Empty;
    public string   InboundFilePattern { get; set; } = string.Empty;
    public string   PickupSchedule     { get; set; } = string.Empty;
    public int      CriticalRules      { get; set; }
    public int      WarningRules       { get; set; }
    public string   LastRunStatus      { get; set; } = string.Empty;
    public int      LastRunWarnings    { get; set; }
    public DateTime? LastRunAt         { get; set; }
    public bool     IsActive           { get; set; } = true;
}

public class PackageConfigSummary
{
    public int      ClientId      { get; set; }
    public int      ClientPackageId { get; set; }
    public string   ClientName    { get; set; } = string.Empty;
    public string   PackageName   { get; set; } = string.Empty;
    public string   Version       { get; set; } = string.Empty;
    public bool     IsActive      { get; set; }
    public DateTime LastUpdated   { get; set; }
    public string   LastUpdatedBy { get; set; } = string.Empty;
}

// ── Edit Package Detail ───────────────────────────────────────────────────────
public class PackageConfigDetailViewModel
{
    // ── Identity ──────────────────────────────────────────────────────────────
    public int    ClientPackageId { get; set; }
    public int    ClientId        { get; set; }
    public string ClientName      { get; set; } = string.Empty;
    public bool   IsActive        { get; set; } = true;
    public int    ConfigVersion   { get; set; } = 1;
    public DateTime? LastChangedAt { get; set; }
    public string LastChangedBy   { get; set; } = string.Empty;

    // ── Tab 1: Package Settings ───────────────────────────────────────────────

    // Package Details
    [Required] public string PackageName   { get; set; } = string.Empty;
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo   { get; set; }

    // Inbound File
    public string FileType         { get; set; } = "Excel";
    public string Delimiter        { get; set; } = string.Empty;
    public string HeaderRow        { get; set; } = "FirstRow";
    public string FileEncoding     { get; set; } = "Windows-1252";
    public string FileNamePattern  { get; set; } = string.Empty;
    public bool   GpgDecryption    { get; set; }
    public string SampleFilePath   { get; set; } = string.Empty;
    public string SheetNameInbound { get; set; } = string.Empty;

    // Pickup Schedule
    public string    PickupDays     { get; set; } = string.Empty;
    public TimeSpan? PickupTime     { get; set; }
    public string    PickupTimeZone { get; set; } = "America/Los_Angeles";

    // SFTP Connection & Folders
    public string   SftpHost          { get; set; } = string.Empty;
    public int      SftpPort          { get; set; } = 22;
    public string   SftpUsername      { get; set; } = string.Empty;
    public string   SftpAuthType      { get; set; } = "Password";
    public string   SftpPickupFolder  { get; set; } = string.Empty;
    public string   SftpArchiveFolder { get; set; } = string.Empty;
    public string   SftpOutputFolder  { get; set; } = string.Empty;
    public DateTime? SftpTestedAt     { get; set; }

    // Output File
    public string OutputFileName  { get; set; } = string.Empty;
    public string OutputFormat    { get; set; } = "Excel";
    public string OutputSheetName { get; set; } = string.Empty;

    // ── Status Summary (read-only, computed server-side) ──────────────────────
    public int  SourceColumnCount { get; set; }
    public int  CriticalRuleCount { get; set; }
    public int  WarningRuleCount  { get; set; }
    public int  OutputColumnCount { get; set; }
    public int  UnattachedRuleCount { get; set; }
    public bool TestRunPassed     { get; set; }

    // ── Navigation ────────────────────────────────────────────────────────────
    public List<PackageConfigSummary> VersionHistory { get; set; } = new();
    public List<PackageConfigSummary> OtherClients   { get; set; } = new();
}

public class FieldMapping
{
    public string SourceField   { get; set; } = string.Empty;
    public string TargetField   { get; set; } = string.Empty;
    public bool   IsRequired    { get; set; }
    public string? DefaultValue  { get; set; }
    public string? TransformRule { get; set; }
}
