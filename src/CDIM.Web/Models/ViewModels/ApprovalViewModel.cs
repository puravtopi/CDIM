namespace CDIM.Web.Models.ViewModels;

public class ApprovalListViewModel
{
    public List<ApprovalItem> Items { get; set; } = new();
}

public class ApprovalItem
{
    public int      FileRunId    { get; set; }
    public string   FileName     { get; set; } = string.Empty;
    public string   ClientName   { get; set; } = string.Empty;
    public int      RecordCount  { get; set; }
    public int      ErrorCount   { get; set; }
    public int      WarningCount { get; set; }
    public DateTime UploadedAt   { get; set; }
    public string   UploadedBy   { get; set; } = string.Empty;
    public bool     IsExpanded   { get; set; }

    public List<FileValidationError> Errors { get; set; } = new();
}

public class FileValidationError
{
    public int    Row       { get; set; }
    public string Severity  { get; set; } = "Error";   // Error | Warning
    public string Message   { get; set; } = string.Empty;
    public string Detail    { get; set; } = string.Empty;
    public string? Field    { get; set; }
    public string? EmployeeId { get; set; }
}

public class ApproveRejectViewModel
{
    public int    FileRunId     { get; set; }
    public string Action        { get; set; } = string.Empty; // Approve | Reject
    public string? RejectReason { get; set; }
}
