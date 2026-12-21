namespace CDIM.Core.Models;

/// <summary>Returned by ICensusProcessingService after processing a census file.</summary>
public class ProcessingResult
{
    public int  TotalRecords  { get; set; }
    public int  ValidRecords  { get; set; }
    public int  ErrorCount    { get; set; }
    public int  WarningCount  { get; set; }

    /// <summary>All validation hits (errors + warnings), one entry per rule-per-row.</summary>
    public List<ProcessingError> Errors { get; set; } = new();

    /// <summary>Summary of each rule that ran (for the Validate step checklist).</summary>
    public List<RuleCheckResult> RuleResults { get; set; } = new();

    /// <summary>Bytes of the scrubbed output XLSX.</summary>
    public byte[] ScrubbedFileBytes { get; set; } = Array.Empty<byte>();

    /// <summary>Bytes of the error-report XLSX.</summary>
    public byte[] ErrorReportBytes { get; set; } = Array.Empty<byte>();

    public string ScrubbedFileName { get; set; } = string.Empty;
    /// <summary>MIME type of the scrubbed file (xlsx or csv, from Package Settings > Output File).</summary>
    public string ScrubbedContentType { get; set; } = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public string ErrorFileName    { get; set; } = string.Empty;
}

/// <summary>One validation hit against a single data row.</summary>
public class ProcessingError
{
    public int    Row       { get; set; }
    public string Employee  { get; set; } = string.Empty;  // "LastName, FirstName"
    public string RuleCode  { get; set; } = string.Empty;  // e.g. V01, W03
    public string Severity  { get; set; } = string.Empty;  // Error | Warning
    public string Field     { get; set; } = string.Empty;
    public string Message   { get; set; } = string.Empty;
}

/// <summary>Per-rule summary shown on the Validate checklist step.</summary>
public class RuleCheckResult
{
    public string RuleCode   { get; set; } = string.Empty;
    public string RuleName   { get; set; } = string.Empty;
    public string Description{ get; set; } = string.Empty;
    /// <summary>Pass | Fail | Warning | Skipped</summary>
    public string Status     { get; set; } = "Pass";
    public int    FailCount  { get; set; }
}
