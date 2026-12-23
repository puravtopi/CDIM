using CDIM.Core.Models;

namespace CDIM.Core.Interfaces.Services;

public interface ICensusProcessingService
{
    /// <summary>
    /// Reads the uploaded Excel file, runs all active validation rules for
    /// the given client package, applies census transformations, and returns
    /// the scrubbed output file + error report as byte arrays.
    /// </summary>
    Task<ProcessingResult> ProcessAsync(
        Stream       fileStream,
        string       originalFileName,
        int          clientPackageId,
        CancellationToken ct = default,
        IProgress<int>?   progress = null);
}
