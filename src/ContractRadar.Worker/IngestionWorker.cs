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
            var to = configuration.GetValue<DateTimeOffset?>("Ingestion:To") ?? DateTimeOffset.UtcNow;
            var from = configuration.GetValue<DateTimeOffset?>("Ingestion:From") ?? to.AddDays(-days);
            if (from >= to || to - from > TimeSpan.FromDays(30))
                throw new InvalidOperationException("Specify a positive ingestion window of at most 30 days.");
            var limit = Math.Clamp(configuration.GetValue("Ingestion:MaxPages", 1), 1, 500);
            logger.LogInformation("Ingestion window: {From} to {To}", from, to);
            var total = 0;
            string? next = null;
            for (var page = 1; page <= limit; page++)
            {
                var (releases, nextLink) = await client.FetchPageAsync(from, to, next, stoppingToken);
                if (releases.Count == 0) { next = null; break; }
                await store.UpsertAsync(releases, stoppingToken);
                total += releases.Count;
                logger.LogInformation("Stored {Count} releases from page {Page}", releases.Count, page);
                if (!string.IsNullOrWhiteSpace(nextLink) && nextLink == next)
                    throw new InvalidOperationException("API returned a repeated pagination cursor.");
                next = nextLink;
                if (string.IsNullOrWhiteSpace(next)) break;
            }
            if (!string.IsNullOrWhiteSpace(next))
                logger.LogWarning("Page limit reached before window was exhausted. Use a narrower date range or higher page limit.");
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
