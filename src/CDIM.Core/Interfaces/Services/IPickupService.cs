namespace CDIM.Core.Interfaces.Services;

public class PickupRunResult
{
    public int    FilesFound { get; set; }
    public int    Processed  { get; set; }
    public int    Failed     { get; set; }
    public int    Skipped    { get; set; }
    public bool   Success    { get; set; }
    public string Message    { get; set; } = string.Empty;
}

public class PickupStatus
{
    public string NextRun   { get; set; } = string.Empty;
    public string LastRun   { get; set; } = string.Empty;
    public string Heartbeat { get; set; } = string.Empty;
    public List<string> Recent { get; set; } = new();
}

public interface IPickupService
{
    /// <summary>Next scheduled run, last run and whether the scheduler is alive (for the Pickup Schedule card).</summary>
    Task<PickupStatus> GetStatusAsync(int clientPackageId);

    /// <summary>Runs every package whose Pickup Schedule (days, time, time zone) is due and has not run yet today.</summary>
    Task RunDueAsync(CancellationToken ct = default);

    /// <summary>Picks up the files waiting for one package: archive copy, process, submit for approval, notify.</summary>
    Task<PickupRunResult> RunPackageAsync(int clientPackageId, string trigger = "Manual",
                                          DateTime? scheduleDate = null, CancellationToken ct = default);
}
