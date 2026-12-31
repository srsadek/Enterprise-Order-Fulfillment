using Google.Cloud.PubSub.V1;
using Google.Protobuf;
using Shared.Contracts.Events;
using System.Text.Json;

namespace OrderIngest.Api.Services;

public sealed class PubSubOrderPublisher(PublisherClient submittedPublisher, PublisherClient cancelledPublisher)
{
    /// <summary>Sends the submitted order to Pub/Sub and returns the broker message ID.</summary>
    public async Task<string> PublishOrderSubmittedAsync(OrderSubmittedEvent orderEvent, CancellationToken cancellationToken)
    {
        var jsonPayload = JsonSerializer.Serialize(orderEvent);

        var pubSubMessage = new PubsubMessage
        {
            Data = ByteString.CopyFromUtf8(jsonPayload),
            Attributes =
            {
                { "eventType", nameof(OrderSubmittedEvent) },
                { "correlationId", orderEvent.CorrelationId },
                { "orderId", orderEvent.OrderId },
                { "customerTier", orderEvent.CustomerTier }
            }
        };

        return await submittedPublisher.PublishAsync(pubSubMessage);
    }

    /// <summary>Sends the cancellation to Pub/Sub and returns the broker message ID.</summary>
    public async Task<string> PublishOrderCancelledAsync(OrderCancelledEvent cancelledEvent, CancellationToken cancellationToken)
    {
        var jsonPayload = JsonSerializer.Serialize(cancelledEvent);

        var pubSubMessage = new PubsubMessage
        {
            Data = ByteString.CopyFromUtf8(jsonPayload),
            Attributes =
            {
                { "eventType", nameof(OrderCancelledEvent) },
                { "correlationId", cancelledEvent.CorrelationId },
                { "orderId", cancelledEvent.OrderId }
            }
        };

        return await cancelledPublisher.PublishAsync(pubSubMessage);
    }
}
