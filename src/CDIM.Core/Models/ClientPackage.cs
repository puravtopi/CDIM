namespace CDIM.Core.Models;

/// <summary>
/// A processing package associated with a client.
/// One client may have many packages; exactly one is flagged IsDefault = true.
/// </summary>
public class ClientPackage
{
    // ── Core ────────────────────────────────────────────────────────────────
    public int      ClientPackageId  { get; set; }
    public int      ClientId         { get; set; }
    public string   PackageName      { get; set; } = string.Empty;
    public bool     IsDefault        { get; set; }
    public bool     IsActive         { get; set; } = true;
    public DateTime CreatedAt        { get; set; }

    // Navigation (populated on detail queries)
    public string   ClientName       { get; set; } = string.Empty;

    // ── Package Details ─────────────────────────────────────────────────────
    public DateTime? EffectiveFrom    { get; set; }
    public DateTime? EffectiveTo      { get; set; }

    // ── Inbound File ────────────────────────────────────────────────────────
    public string   FileType          { get; set; } = string.Empty;   // CSV, Excel, Fixed
    public string   Delimiter         { get; set; } = string.Empty;   // Comma, Tab, Pipe, etc.
    public string   HeaderRow         { get; set; } = string.Empty;   // FirstRow, None
    public string   FileEncoding      { get; set; } = string.Empty;   // UTF-8, Latin-1, etc.
    public string   FileNamePattern   { get; set; } = string.Empty;
    public bool     GpgDecryption     { get; set; }
    public string   SampleFilePath    { get; set; } = string.Empty;
    public string   SheetNameInbound  { get; set; } = string.Empty;

    // ── Pickup Schedule ─────────────────────────────────────────────────────
    public string    PickupDays       { get; set; } = string.Empty;   // e.g. "Mon,Thu"
    public TimeSpan? PickupTime       { get; set; }                   // MySQL TIME column
    public string    PickupTimeZone   { get; set; } = string.Empty;

    // ── SFTP ────────────────────────────────────────────────────────────────
    public string   SftpInboundPath   { get; set; } = string.Empty;   // kept for compatibility
    public string   SftpOutboundPath  { get; set; } = string.Empty;   // kept for compatibility
    public string   SftpHost          { get; set; } = string.Empty;
    public int      SftpPort          { get; set; } = 22;
    public string   SftpUsername      { get; set; } = string.Empty;
    public string   SftpAuthType      { get; set; } = string.Empty;   // Password, KeyFile
    public string   SftpPickupFolder  { get; set; } = string.Empty;
    public string   SftpArchiveFolder { get; set; } = string.Empty;
    public string   SftpOutputFolder  { get; set; } = string.Empty;

    // ── Output File ─────────────────────────────────────────────────────────
    public string   OutputFileName    { get; set; } = string.Empty;
    public string   OutputFormat      { get; set; } = string.Empty;   // CSV, Excel
    public string   OutputSheetName   { get; set; } = string.Empty;
}

/// <summary>
/// Flattened row returned by GetAllWithLastRunAsync —
/// one row per package with the most-recent FileRun stats joined in.
/// </summary>
public class PackageListRow
{
    // Package fields
    public int      ClientPackageId    { get; set; }
    public int      ClientId           { get; set; }
    public string   ClientName         { get; set; } = string.Empty;
    public string   PackageName        { get; set; } = string.Empty;
    public string   SftpInboundPath    { get; set; } = string.Empty;
    public string?  FileNamePattern    { get; set; }
    public string?  PickupDays         { get; set; }
    public TimeSpan? PickupTime        { get; set; }
    public bool     IsActive           { get; set; }

    // Last-run fields (nullable — package may never have run)
    public int?     LastFileRunId      { get; set; }
    public string?  LastRunStatus      { get; set; }
    public int?     LastRunErrorCount  { get; set; }
    public int?     LastRunWarnCount   { get; set; }
    public DateTime? LastRunAt         { get; set; }
}
