namespace Recruitment.Gorilla.API.Services.Background;

/// <summary>
/// Runs <see cref="CvTextBackfillService"/> once after startup, off the request path. A failure is logged and the next
/// start continues where this one stopped: rows already read are skipped.
/// </summary>
public class CvTextBackfillWorker(IServiceScopeFactory scopeFactory, ILogger<CvTextBackfillWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield(); // Reading files is synchronous work; do not hold up startup.
        try
        {
            using var scope = scopeFactory.CreateScope();
            var read = await scope.ServiceProvider.GetRequiredService<CvTextBackfillService>().RunAsync(stoppingToken);
            if (read > 0) logger.LogInformation("Indexed the text of {Count} CV(s) stored before full-text search.", read);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Indexing the text of existing CVs failed; it continues on the next start.");
        }
    }
}
