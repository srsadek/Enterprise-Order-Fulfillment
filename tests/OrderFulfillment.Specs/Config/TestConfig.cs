using System.Text.Json;
using Google.Api.Gax;

namespace OrderFulfillment.Specs.Config;

internal static class TestConfig
{
    private static readonly Dictionary<string, string> Settings = Load("appsettings.json");
    public static string EnvironmentName { get; }
    public static bool IsLocal => EnvironmentName == "Local";
    public static EmulatorDetection Detection => IsLocal ? EmulatorDetection.EmulatorOnly : EmulatorDetection.None;
    public static string ProjectId => Required("GCP_PROJECT_ID");
    public static string AuditSubscription => Required("DLQ_AUDIT_SUBSCRIPTION");
    public static string SpannerConnectionString =>
        $"Data Source=projects/{ProjectId}/instances/{Required("SPANNER_INSTANCE_ID")}/databases/{Required("SPANNER_DATABASE_ID")}";

    static TestConfig()
    {
        var name = Environment.GetEnvironmentVariable("TEST_ENVIRONMENT") ?? "Local";
        EnvironmentName = new[] { "Local", "Dev", "QA", "Staging" }
            .SingleOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("TEST_ENVIRONMENT must be Local, Dev, QA or Staging.");

        foreach (var setting in Load($"appsettings.{EnvironmentName}.json"))
            Settings[setting.Key] = setting.Value;

        if (IsLocal)
        {
            foreach (var key in new[] { "SPANNER_EMULATOR_HOST", "PUBSUB_EMULATOR_HOST" })
                Environment.SetEnvironmentVariable(key, Required(key));
        }
    }

    public static string SubmittedTopic => Required("ORDERS_SUBMITTED_TOPIC");

    /// <summary>Builds an HTTP client for the selected API and applies the configured bearer token.</summary>
    public static HttpClient CreateHttpClient()
    {
        const string key = "API_BASE_URL";
        var address = new Uri(Required(key).TrimEnd('/') + "/", UriKind.Absolute);
        if (!IsLocal && address.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{key} must use HTTPS in {EnvironmentName}.");

        var client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
        if (!IsLocal)
        {
            var token = Environment.GetEnvironmentVariable("API_TOKEN");
            if (!string.IsNullOrWhiteSpace(token))
                client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        }
        return client;
    }

    private static Dictionary<string, string> Load(string file) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Config", file)))!;

    private static string Required(string key)
    {
        var value = Environment.GetEnvironmentVariable(key) ?? Settings.GetValueOrDefault(key);
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Set {key} for {EnvironmentName}.");
    }
}
