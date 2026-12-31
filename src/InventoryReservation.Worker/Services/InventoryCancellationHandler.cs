using System.Text.Json;
using Google.Cloud.PubSub.V1;
using InventoryReservation.Worker.Repositories;
using Shared.Contracts.Events;

namespace InventoryReservation.Worker.Services;

public sealed class InventoryCancellationHandler(SpannerInventoryRepository repository, ILogger<InventoryCancellationHandler> logger)
{
    /// <summary>Processes a cancellation and releases any inventory reserved for the order.</summary>
    public async Task<SubscriberClient.Reply> HandleMessageAsync(PubsubMessage message, CancellationToken cancellationToken)
    {
        var rawPayload = message.Data.ToStringUtf8();
        var correlationId = message.Attributes.GetValueOrDefault("correlationId", "UNKNOWN");
        var orderId = message.Attributes.GetValueOrDefault("orderId", "UNKNOWN");

        OrderCancelledEvent? cancelledEvent;
        try
        {
            cancelledEvent = JsonSerializer.Deserialize<OrderCancelledEvent>(rawPayload);
            if (cancelledEvent is null)
            {
                logger.LogWarning("Null OrderCancelledEvent payload [OrderId: {OrderId}, CorrelationId: {CorrelationId}]",
                    orderId, correlationId);
                return SubscriberClient.Reply.Ack;
            }
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Malformed OrderCancelledEvent JSON [OrderId: {OrderId}, CorrelationId: {CorrelationId}]",
                orderId, correlationId);
            return SubscriberClient.Reply.Ack;
        }

        var finalStatus = await repository.ReleaseInventoryAsync(cancelledEvent, cancellationToken);

        logger.LogInformation(
            "Order cancellation processed [OrderId: {OrderId}, CorrelationId: {CorrelationId}, FinalStatus: {Status}]",
            cancelledEvent.OrderId, cancelledEvent.CorrelationId, finalStatus);

        return SubscriberClient.Reply.Ack;
    }
}
