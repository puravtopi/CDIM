namespace CDIM.Core.Models;

public class Client
{
    public int      ClientId   { get; set; }
    public string   Name       { get; set; } = string.Empty;
    public bool     IsActive   { get; set; } = true;
    public DateTime CreatedAt  { get; set; }

    // ── Populated by JOIN in list/detail queries ───────────────────────────
    /// <summary>Name of the default package (null if client has no packages yet).</summary>
    public string?  DefaultPackageName      { get; set; }
    public string?  DefaultSftpInboundPath  { get; set; }
    public string?  DefaultSftpOutboundPath { get; set; }
    /// <summary>Total number of packages (active + inactive).</summary>
    public int      PackageCount            { get; set; }
}
