using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface IPackageHistoryService
{
    /// <summary>Records one change as the next version of the package. Never throws.</summary>
    Task LogAsync(int clientPackageId, string changedBy, string summary, string? details = null);

    /// <summary>All recorded changes for a package, newest first.</summary>
    Task<IReadOnlyList<PackageChange>> GetAsync(int clientPackageId);
}
