using CDIM.Core.Interfaces.Services;

namespace CDIM.Worker;

/// <summary>
/// The Windows-service job. Every minute it asks the pickup service which packages are due
/// according to their Pickup Schedule (days, time, time zone in Package Config) and runs them:
/// SFTP pickup -> file processing -> auto-approval / approval queue -> archive.
/// It reads the schedule from the CDIM database, so it works even when the website is not running.
/// </summary>
public class PickupWorker : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PickupWorker> _logger;

    public PickupWorker(IServiceScopeFactory scopes, ILogger<PickupWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("CDIM Pickup Service started (checks the Pickup Schedule every minute)");
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // a new scope per tick = a fresh DB connection and fresh services each minute
                var started = DateTime.Now;
                _logger.LogInformation("Schedule check started");
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IPickupService>().RunDueAsync(stoppingToken);
                _logger.LogInformation("Schedule check finished in {Ms} ms", (int)(DateTime.Now - started).TotalMilliseconds);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogError(ex, "Scheduled pickup run failed; will retry on the next minute"); }

            try { await Task.Delay(Tick, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
        _logger.LogInformation("CDIM Pickup Service stopped");
    }
}
