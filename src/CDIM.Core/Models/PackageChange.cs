namespace CDIM.Core.Models;

public class PackageChange
{
    public int      ChangeId        { get; set; }
    public int      ClientPackageId { get; set; }
    public int      VersionNo       { get; set; }
    public DateTime ChangedAt       { get; set; }
    public string   ChangedBy       { get; set; } = string.Empty;
    public string   Summary         { get; set; } = string.Empty;
    public string?  Details         { get; set; }
}
