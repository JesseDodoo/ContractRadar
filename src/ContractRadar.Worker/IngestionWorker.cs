using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContractRadar.Worker;

public sealed class IngestionWorker(
    ProcurementClient client,
    NoticeStore store,
    IConfiguration configuration,
    ILogger<IngestionWorker> logger,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await store.InitialiseAsync(stoppingToken);
            // Small, bounded pilot. No assumptions about long-running paging or all historic data.
            var days = Math.Clamp(configuration.GetValue("Ingestion:LookbackDays", 1), 1, 30);
            var to = DateTimeOffset.UtcNow;
            var from = to.AddDays(-days);
            var limit = Math.Clamp(configuration.GetValue("Ingestion:MaxPages", 1), 1, 25);
            var total = 0;
            string? next = null;
            for (var page = 1; page <= limit; page++)
            {
                var (releases, nextLink) = await client.FetchPageAsync(from, to, next, stoppingToken);
                if (releases.Count == 0) break;
                await store.UpsertAsync(releases, stoppingToken);
                total += releases.Count;
                logger.LogInformation("Stored {Count} releases from page {Page}", releases.Count, page);
                next = nextLink;
                if (string.IsNullOrWhiteSpace(next)) break;
            }
            logger.LogInformation("Ingestion completed: {Count} raw releases stored", total);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected on application shutdown.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ingestion failed");
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }
}
