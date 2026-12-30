namespace Recruitment.Gorilla.API.Services.Background;

/// <summary>
/// Clears out what the app no longer needs, once at startup and then daily (#277). A failed pass is logged and tried again the
/// next day: like the other workers, it must never take the host down.
/// </summary>
public class HousekeepingWorker(IServiceScopeFactory scopeFactory, ILogger<HousekeepingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        try
        {
            do
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var tokens = await scope.ServiceProvider.GetRequiredService<RefreshTokenPurge>().RunAsync(DateTime.UtcNow, stoppingToken);
                    if (tokens > 0) logger.LogInformation("Deleted {Count} old refresh tokens.", tokens);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Housekeeping failed; it runs again tomorrow.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }
}
