using Google.Cloud.PubSub.V1;
using InventoryReservation.Worker.Services;

namespace InventoryReservation.Worker.Workers;

public sealed class InventoryCancellationWorker(SubscriberClient subscriberClient, InventoryCancellationHandler handler,
    ILogger<InventoryCancellationWorker> logger) : BackgroundService
{
    /// <summary>Listens for cancellation events and passes them to the cancellation handler.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("InventoryCancellationWorker listening on {Subscription}...",
            subscriberClient.SubscriptionName);

        await subscriberClient.StartAsync((message, token) => handler.HandleMessageAsync(message, token));
    }

    /// <summary>Stops pulling messages and waits for in-flight handlers to finish.</summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Gracefully shutting down InventoryCancellationWorker...");
        var shutdownOptions = new SubscriberClient.ShutdownOptions
        {
            Mode = SubscriberClient.ShutdownMode.WaitForProcessing
        };
        await subscriberClient.StopAsync(shutdownOptions, cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
