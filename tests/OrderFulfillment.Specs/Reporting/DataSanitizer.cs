using System.Text.Json;
using System.Text.Json.Nodes;
using System.Net.Http.Headers;

namespace OrderFulfillment.Specs.Reporting
{
    internal static class DataSanitizer
    {
        private static readonly LoggingSettings Settings = LoadSettings();

        /// <summary>Creates a sanitized JSON copy without modifying the original data.</summary>
        public static string SanitizeJson(object data)
        {
            try
            {
                var node = data is string json
                    ? JsonNode.Parse(json)
                    : JsonSerializer.SerializeToNode(data);

                if (node is not JsonObject && node is not JsonArray)
                    return JsonSerializer.Serialize(Settings.MaskValue);

                SanitizeNode(node);

                return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            }
            catch (JsonException)
            {
                return JsonSerializer.Serialize("[Invalid JSON - content withheld]");
            }
        }

        /// <summary>Masks HTTP headers unless explicitly approved for reporting.</summary>
        public static Dictionary<string, string> SanitizeHeaders(HttpHeaders headers)
        {
            var sanitized = new Dictionary<string, string>();

            foreach (var header in headers)
            {
                var isSensitive = Settings.SensitiveHeaders.Contains(
                    header.Key, StringComparer.OrdinalIgnoreCase);

                var isAllowed = Settings.AllowedHeaders.Contains(
                    header.Key, StringComparer.OrdinalIgnoreCase);

                sanitized[header.Key] = isAllowed && !isSensitive
                    ? string.Join(", ", header.Value)
                    : Settings.MaskValue;
            }

            return sanitized;
        }

        private static LoggingSettings LoadSettings()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Config", "logging.json");
            var json = File.ReadAllText(path);

            return JsonSerializer.Deserialize<LoggingSettings>(json)
                ?? throw new InvalidOperationException("Invalid logging configuration.");
        }

        private static bool ShouldMask(string fieldName)
        {
            if (Settings.SensitiveFields.Contains(fieldName, StringComparer.OrdinalIgnoreCase))
                return true;

            if (Settings.SensitiveHeaders.Contains(fieldName, StringComparer.OrdinalIgnoreCase))
                return true;

            if (!TestConfig.IsLocal)
                return !Settings.AllowedFields.Contains(fieldName, StringComparer.OrdinalIgnoreCase);

            return false;
        }

        private static void SanitizeNode(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                foreach (var property in obj.ToList())
                {
                    if (ShouldMask(property.Key))
                        obj[property.Key] = Settings.MaskValue;
                    else
                        SanitizeNode(property.Value);
                }
            }
            else if (node is JsonArray array)
            {
                for (int i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonObject or JsonArray)
                        SanitizeNode(array[i]);
                    else if (array[i] is JsonValue)
                        array[i] = Settings.MaskValue;
                }
            }
        }

        private sealed class LoggingSettings
        {
            public required string[] SensitiveFields { get; init; }
            public required string[] SensitiveHeaders { get; init; }
            public required string[] AllowedFields { get; init; }
            public required string MaskValue { get; init; }
            public required string[] AllowedHeaders { get; init; }
        }
    }
}
