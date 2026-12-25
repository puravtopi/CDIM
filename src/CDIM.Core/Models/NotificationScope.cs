namespace CDIM.Core.Models;

/// <summary>
/// Which notifications one signed-in user may see: only those that belong to a client they have access to
/// (and only if their role takes part in file processing / approval).
/// </summary>
public class NotificationScope
{
    /// <summary>true = no client restriction (Admin, or Client Access = All).</summary>
    public bool Unrestricted { get; set; }
    /// <summary>When restricted: the client names the user may see. Empty = nothing.</summary>
    public List<string> Clients { get; set; } = new();
    /// <summary>true = the user's role has no part in processing, so no notifications at all.</summary>
    public bool None { get; set; }
}
