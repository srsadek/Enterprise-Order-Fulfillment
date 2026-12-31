using Google.Cloud.PubSub.V1;

namespace OrderFulfillment.Specs.Config;

internal static class PubSubClientFactory
{
    /// <summary>Creates a publisher for the configured order submission topic.</summary>
    public static Task<PublisherClient> CreatePublisherAsync() =>
        new PublisherClientBuilder
        {
            TopicName = TopicName.FromProjectTopic(TestConfig.ProjectId, TestConfig.SubmittedTopic),
            EmulatorDetection = TestConfig.Detection
        }.BuildAsync();

    /// <summary>Creates a client for pulling and acknowledging messages in the selected environment.</summary>
    public static Task<SubscriberServiceApiClient> CreateSubscriberAsync() =>
        new SubscriberServiceApiClientBuilder
        {
            EmulatorDetection = TestConfig.Detection
        }.BuildAsync();
}
