using OrderProcessor.Worker.Services;

namespace OrderProcessor.Worker.Workers;

public sealed class OutboxRelayWorker(OutboxRelayProcessor processor, ILogger<OutboxRelayWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>Polls the outbox once per second until the host requests shutdown.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("OutboxRelayWorker started (polling every {IntervalSeconds}s)...", PollInterval.TotalSeconds);

        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await processor.ProcessPendingBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error while polling OutboxMessages.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }

        logger.LogInformation("OutboxRelayWorker stopped.");
    }
}
