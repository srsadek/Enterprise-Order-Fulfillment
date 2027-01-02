using Allure.Net.Commons;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OrderFulfillment.Specs.Reporting
{
    public static class AllureLogger
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        /// <summary>Attaches a sanitized JSON object or JSON string.</summary>
        public static void Json(string name, object data)
        {
            var json = DataSanitizer.SanitizeJson(data);
            Attach(name, json, "application/json", ".json");
        }

        /// <summary>Attaches HTTP headers after masking unapproved values.</summary>
        public static void Headers(string name, HttpHeaders headers)
        {
            var sanitized = DataSanitizer.SanitizeHeaders(headers);
            var json = JsonSerializer.Serialize(sanitized, JsonOptions);

            Attach(name, json, "application/json", ".json");
        }

        /// <summary>Attaches the SQL template without its bound parameter values.</summary>
        public static void Sql(string sql)
        {
            Attach("Spanner query", sql, "text/plain", ".sql");
        }

        /// <summary>Records an informational message.</summary>
        public static void Info(string message)
        {
            Attach("INFO", message, "text/plain", ".txt");
        }

        /// <summary>Records a warning without failing the scenario.</summary>
        public static void Warn(string message)
        {
            Attach("WARNING", message, "text/plain", ".txt");
        }

        /// <summary>Records an error without changing the test result.</summary>
        public static void Error(string message)
        {
            Attach("ERROR", message, "text/plain", ".txt");
        }

        private static void Attach(string name, string content, string type, string extension)
        {
            AllureApi.AddAttachment(name, type, Encoding.UTF8.GetBytes(content), extension);
        }

    }
}
