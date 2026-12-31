using Google.Cloud.Spanner.Data;

namespace OrderFulfillment.Specs.Config;

internal static class SpannerConnectionFactory
{
    /// <summary>Creates a Spanner connection configured for the selected test environment.</summary>
    public static SpannerConnection Create() =>
        new(new SpannerConnectionStringBuilder(TestConfig.SpannerConnectionString)
        {
            EmulatorDetection = TestConfig.Detection
        });
}
