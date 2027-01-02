using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrderFulfillment.Specs.Clients;

public sealed class OrderApiClient
{
    private static readonly HttpClient Client = TestConfig.CreateHttpClient();

    /// <summary>Submits an order and returns the HTTP status, order ID, response body and correlation header.</summary>
    public async Task<(int StatusCode, string? OrderId, string Body, string? CorrelationHeader)> PostOrderRawAsync(CreateOrderRequest payload, string correlationId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/orders")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Correlation-ID", correlationId);

        AllureLogger.Json("POST /api/orders - Request", payload);
        AllureLogger.Headers("Request Headers", request.Headers);

        var stopwatch = Stopwatch.StartNew();
        using var response = await Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        stopwatch.Stop();

        AllureLogger.Json("POST /api/orders - Response", body);
        AllureLogger.Headers("Response Headers", response.Headers);
        AllureLogger.Info($"HTTP {(int)response.StatusCode} - {stopwatch.ElapsedMilliseconds} ms");

        string? orderId = null;
        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(body))
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("orderId", out var orderIdProp))
                orderId = orderIdProp.GetString();
        }

        response.Headers.TryGetValues("X-Correlation-ID", out var corrValues);
        return ((int)response.StatusCode, orderId, body, corrValues?.FirstOrDefault());
    }

    /// <summary>Reads the current order state and returns null while the API responds with HTTP 404.</summary>
    public async Task<OrderStatusSnapshot?> GetOrderStatusAsync(string orderId)
    {
        using var response = await Client.GetAsync($"api/orders/{orderId}");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        if (!response.IsSuccessStatusCode)
        {
            AllureLogger.Error($"GET /api/orders failed with HTTP {(int)response.StatusCode}");
            response.EnsureSuccessStatusCode();
        }

        return await response.Content.ReadFromJsonAsync<OrderStatusSnapshot>();
    }
}
