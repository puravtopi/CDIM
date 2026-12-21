namespace CDIM.Core.Models;

/// <summary>One entry of the bell / notification tray.</summary>
public class AppNotification
{
    public int       NotificationId  { get; set; }
    public int?      ClientPackageId { get; set; }
    public int?      FileRunId       { get; set; }
    /// <summary>info | success | warning | error</summary>
    public string    Severity        { get; set; } = "info";
    public string    Title           { get; set; } = string.Empty;
    public string?   Message         { get; set; }
    public string?   Source          { get; set; }
    public string?   Link            { get; set; }
    public DateTime  CreatedAt       { get; set; }      // UTC
    public bool      IsRead          { get; set; }
}
