namespace CDIM.Core.Models;

public class FileRun
{
    public int      FileRunId        { get; set; }
    public int      ClientId         { get; set; }
    public string   FileName         { get; set; } = string.Empty;
    public string   OriginalFileName { get; set; } = string.Empty;
    public int      RecordCount      { get; set; }
    public int      ValidRecords     { get; set; }
    public int      ErrorCount       { get; set; }
    public int      WarningCount     { get; set; }
    public string   Status           { get; set; } = "Uploaded";
    public string?  OutputFilePath   { get; set; }
    public string   UploadedBy       { get; set; } = string.Empty;
    public DateTime UploadedAt       { get; set; }
    public DateTime? ProcessedAt     { get; set; }
    public int?     ClientPackageId  { get; set; }

    // Navigation (populated by joins)
    public string ClientName { get; set; } = string.Empty;
    public string? PackageName { get; set; }
}

public static class FileRunStatus
{
    public const string Uploaded        = "Uploaded";
    public const string Validating      = "Validating";
    public const string PendingApproval = "PendingApproval";
    public const string Approved        = "Approved";
    public const string Rejected        = "Rejected";
    public const string Delivered       = "Delivered";
    public const string Failed          = "Failed";
}
