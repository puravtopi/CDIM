namespace CDIM.Core.Models;

public class ActivityLog
{
    public int      LogId     { get; set; }
    public int?     UserId    { get; set; }
    public int?     ClientId  { get; set; }
    public int?     FileRunId { get; set; }
    public string   Action    { get; set; } = string.Empty;
    public string?  Detail    { get; set; }
    public DateTime CreatedAt { get; set; }
}
