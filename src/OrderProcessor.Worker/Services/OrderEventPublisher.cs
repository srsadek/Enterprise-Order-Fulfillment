using Google.Cloud.PubSub.V1;
using Google.Protobuf;
using OrderProcessor.Worker.Repositories;
using Shared.Contracts.Events;
using System.Text.Json;

namespace OrderProcessor.Worker.Services;

public sealed class OrderEventPublisher(PublisherClient confirmedPublisher, PublisherClient dlqPublisher)
{
    /// <summary>Publishes the stored confirmation with the same outbox ID on every attempt.</summary>
    public async Task PublishOutboxConfirmedAsync(PendingOutboxMessage outbox)
    {
        var message = new PubsubMessage
        {
            Data = ByteString.CopyFromUtf8(outbox.Payload),
            Attributes =
            {
                { "eventType", outbox.EventType },
                { "orderId", outbox.AggregateId },
                { "correlationId", outbox.CorrelationId },
                { "outboxId", outbox.OutboxId }
            }
        };

        await confirmedPublisher.PublishAsync(message);
    }

    /// <summary>Publishes a rejected submission and its rejection reason to the dead-letter topic.</summary>
    public async Task PublishToDlqAsync(OrderRejectedEvent rejectedEvent)
    {
        var json = JsonSerializer.Serialize(rejectedEvent);
        var message = new PubsubMessage
        {
            Data = ByteString.CopyFromUtf8(json),
            Attributes =
            {
                { "eventType", nameof(OrderRejectedEvent) },
                { "orderId", rejectedEvent.OrderId },
                { "correlationId", rejectedEvent.CorrelationId },
                { "reason", rejectedEvent.Reason }
            }
        };

        await dlqPublisher.PublishAsync(message);
    }
}
