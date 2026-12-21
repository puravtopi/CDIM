using System.Security.Claims;

namespace CDIM.Web.Filters;

/// <summary>
/// Client scoping for the signed-in user. The "ClientAccess" claim is set at login from Users > Client Access:
/// "All" (or empty) means every client, otherwise a comma separated list of client names.
/// </summary>
public static class ClientScope
{
    /// <summary>Null = the user can see every client; otherwise the set of client names they may see.</summary>
    public static HashSet<string>? Allowed(ClaimsPrincipal user)
    {
        var raw = user.FindFirst("ClientAccess")?.Value;
        if (string.IsNullOrWhiteSpace(raw) || raw.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            return null;

        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                  .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static bool Has(ClaimsPrincipal user, string? clientName)
    {
        var allowed = Allowed(user);
        return allowed == null || (!string.IsNullOrWhiteSpace(clientName) && allowed.Contains(clientName.Trim()));
    }
}
