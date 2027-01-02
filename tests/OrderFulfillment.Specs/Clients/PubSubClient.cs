using System.Text.Json;
using Google.Api.Gax;
using Google.Api.Gax.Grpc;
using Google.Cloud.PubSub.V1;
using Google.Protobuf;
using Grpc.Core;

namespace OrderFulfillment.Specs.Clients;

public sealed class PubSubClient
{
    /// <summary>Sends the supplied payload and attributes to the configured order submission topic.</summary>
    public async Task PublishRawMessageAsync(string payload, IDictionary<string, string>? attributes = null)
    {
        AllureLogger.Json("Pub/Sub submission", payload);
        var publisher = await PubSubClientFactory.CreatePublisherAsync();

        try
        {
            var message = new PubsubMessage
            {
                Data = ByteString.CopyFromUtf8(payload)
            };

            if (attributes is not null)
            {
                foreach (var (key, value) in attributes)
                {
                    message.Attributes[key] = value;
                }
            }

            var messageId = await publisher.PublishAsync(message);
            AllureLogger.Json("Pub/Sub publish receipt", new
            {
                Topic = TestConfig.SubmittedTopic,
                MessageId = messageId,
                CorrelationId = message.Attributes.GetValueOrDefault("correlationId"),
                OrderId = message.Attributes.GetValueOrDefault("orderId")
            });
        }
        finally
        {
            await publisher.ShutdownAsync(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>Waits for and acknowledges the rejected event with the requested correlation ID.</summary>
    public async Task<OrderRejectedEvent?> WaitForDlqMessageAsync(string subscriptionId, string correlationId)
    {
        var subscriber = await PubSubClientFactory.CreateSubscriberAsync();

        var subName = SubscriptionName.FromProjectSubscription(TestConfig.ProjectId, subscriptionId);

        return await AsyncPoller.WaitUntilAsync(
            probe: async () =>
            {
                var pulled = await PullOnceAsync(subscriber, subName, TimeSpan.FromSeconds(1));
                if (pulled.Count == 0)
                    return null;

                foreach (var item in pulled)
                {
                    var rejected = JsonSerializer.Deserialize<OrderRejectedEvent>(item.Payload);
                    if (rejected is not null &&
                        string.Equals(rejected.CorrelationId, correlationId, StringComparison.Ordinal))
                    {
                        // The rejected event may contain an untrusted raw payload.
                        AllureLogger.Json("Matched dead-letter event", new
                        {
                            Subscription = subscriptionId,
                            rejected.OrderId,
                            rejected.CorrelationId,
                            rejected.RejectedAtUtc
                        });
                        await subscriber.AcknowledgeAsync(subName, new[] { item.AckId });
                        return rejected;
                    }
                }

                return null;
            },
            predicate: evt => evt is not null,
            timeout: TimeSpan.FromSeconds(20),
            interval: TimeSpan.FromMilliseconds(250),
            description: $"OrderRejectedEvent on {subscriptionId} for correlationId {correlationId}");
    }

    private static async Task<List<(string AckId, string Payload)>> PullOnceAsync(SubscriberServiceApiClient subscriber, SubscriptionName subName, TimeSpan timeout)
    {
        try
        {
            var response = await subscriber.PullAsync(
                new PullRequest
                {
                    SubscriptionAsSubscriptionName = subName,
                    MaxMessages = 20
                },
                CallSettings.FromExpiration(Expiration.FromTimeout(timeout)));

            return response.ReceivedMessages
                .Select(m => (m.AckId, m.Message.Data.ToStringUtf8()))
                .ToList();
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
        {
            return [];
        }
    }
}
