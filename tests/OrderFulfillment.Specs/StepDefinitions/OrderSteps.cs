namespace OrderFulfillment.Specs.StepDefinitions;

[Binding]
public sealed class OrderSteps(OrderTestContext context, OrderApiClient api)
{
    /// <summary>Submits a single-item order and saves its correlation ID and response.</summary>
    [When(@"I submit an order via POST \/api\/orders for customer ""(.*)"" with (\d+) units? of ""(.*)"" at ([\d.]+) in ""(.*)""")]
    public async Task WhenISubmitAnOrderViaPost(string customerId, int quantity, string sku, decimal unitPrice, string region)
    {
        var correlationId = $"e2e-{Guid.NewGuid():N}"[..20];
        context.LastCorrelationId = correlationId;

        var payload = BuildRequest(customerId, quantity, sku, unitPrice, region);
        await SendCreateOrderAsync(payload, correlationId);
    }

    /// <summary>Sends an invalid customer, quantity or price from a validation example.</summary>
    [When(@"I submit an order with customer ID ""(.*)"" and quantity (\d+) at (-?[\d.]+)")]
    public async Task SubmitInvalidOrder(string customerId, int quantity, decimal price)
    {
        var correlationId = Guid.NewGuid().ToString("N");
        context.LastCorrelationId = correlationId;
        var payload = BuildRequest(customerId, quantity, "SKU-FLASH-001", price, "US-EAST");
        await SendCreateOrderAsync(payload, correlationId);
    }

    /// <summary>Submits two items together to exercise all-or-nothing reservation.</summary>
    [When(@"I submit a multi-item order with (\d+) units? of ""(.*)"" in ""(.*)"" and (\d+) units? of ""(.*)"" in ""(.*)""")]
    public async Task WhenISubmitAMultiItemOrder(int qty1, string sku1, string region1, int qty2, string sku2, string region2)
    {
        var correlationId = $"e2e-multi-{Guid.NewGuid():N}"[..22];
        context.LastCorrelationId = correlationId;

        var payload = new CreateOrderRequest(
            CustomerId: "CUST-E2E-MULTI",
            CustomerEmail: "ops@enterprise.io",
            CustomerTier: "ENTERPRISE",
            PaymentMethod: "WIRE_TRANSFER",
            Currency: "USD",
            Address: new AddressDto("500 Server Ave", "New York", "NY", "10001", "USA"),
            Items:
            [
                new OrderItemRequestDto(sku1, $"Product {sku1}", qty1, 150.00m, region1),
                new OrderItemRequestDto(sku2, $"Product {sku2}", qty2, 100.00m, region2)
            ]);

        await SendCreateOrderAsync(payload, correlationId);
    }

    /// <summary>Submits two orders concurrently and checks that they receive different order IDs.</summary>
    [When(@"two customers each order one unit of ""(.*)"" in ""(.*)"" concurrently")]
    public async Task SubmitConcurrentOrders(string sku, string region)
    {
        var first = BuildRequest("CUST-01", 1, sku, 150m, region);
        var second = BuildRequest("CUST-02", 1, sku, 150m, region);
        var responses = await Task.WhenAll(
            api.PostOrderRawAsync(first, Guid.NewGuid().ToString("N")),
            api.PostOrderRawAsync(second, Guid.NewGuid().ToString("N")));

        foreach (var response in responses)
        {
            Assert.Equal(202, response.StatusCode);
            Assert.NotNull(response.OrderId);
            context.ConcurrentOrderIds.Add(response.OrderId);
        }
        Assert.NotEqual(context.ConcurrentOrderIds[0], context.ConcurrentOrderIds[1]);
    }

    /// <summary>Checks the response status and the format of the new order ID.</summary>
    [Then(@"the API should respond with HTTP (\d+) Accepted and an OrderId")]
    public void ThenTheApiShouldRespondWithAcceptedAndAnOrderId(int expectedStatusCode)
    {
        Assert.Equal(expectedStatusCode, context.LastStatusCode);
        Assert.False(string.IsNullOrWhiteSpace(context.LastOrderId));
        Assert.StartsWith("ORD-", context.LastOrderId);
    }

    /// <summary>Checks that the API returns the original correlation ID.</summary>
    [Then(@"the API should respond with HTTP (\d+) Accepted and echo X-Correlation-ID")]
    public void ThenTheApiShouldRespondWithAcceptedAndEchoCorrelationId(int expectedStatusCode)
    {
        Assert.Equal(expectedStatusCode, context.LastStatusCode);
        Assert.False(string.IsNullOrWhiteSpace(context.LastOrderId));
        Assert.Equal(context.LastCorrelationId, context.LastResponseCorrelationHeader);
    }

    /// <summary>Checks the rejection status for an invalid order.</summary>
    [Then(@"the API should respond with HTTP (\d+) Bad Request")]
    public void ThenTheApiShouldRespondWithBadRequest(int expectedStatusCode)
    {
        Assert.Equal(expectedStatusCode, context.LastStatusCode);
    }

    /// <summary>Waits for the requested order status and saves the result for subsequent checks.</summary>
    [Then(@"polling GET /api/orders should eventually reach status ""(.*)""")]
    public async Task PollGetOrderUntilStatusAsync(string expectedStatus)
    {
        Assert.NotNull(context.LastOrderId);
        context.LastOrderStatus = await WaitForStatusAsync(context.LastOrderId, expectedStatus);
    }

    /// <summary>Waits for both concurrent orders to reach the expected status.</summary>
    [Then(@"both orders should reach ""(.*)""")]
    public async Task BothOrdersShouldReachStatus(string expectedStatus)
    {
        Assert.Equal(2, context.ConcurrentOrderIds.Count);
        foreach (var id in context.ConcurrentOrderIds)
            await WaitForStatusAsync(id, expectedStatus);
    }

    private async Task<OrderStatusSnapshot> WaitForStatusAsync(string orderId, string expectedStatus)
    {
        var order = await AsyncPoller.WaitUntilAsync(
            probe: () => api.GetOrderStatusAsync(orderId),
            predicate: order => order.Status == expectedStatus,
            timeout: TimeSpan.FromSeconds(25),
            description: $"order {orderId} to reach {expectedStatus}");

        AllureLogger.Json("GET /api/orders - Final order status", order);
        return order;
    }

    /// <summary>Checks the reservation status for the requested SKU.</summary>
    [Then(@"the order should record a ""(.*)"" reservation for ""(.*)""")]
    public void ThenTheOrderShouldRecordReservationForSku(string expectedStatus, string sku)
    {
        Assert.NotNull(context.LastOrderStatus);
        var match = context.LastOrderStatus.Reservations
            .FirstOrDefault(r => string.Equals(r.Sku, sku, StringComparison.Ordinal));

        Assert.NotNull(match);
        Assert.Equal(expectedStatus, match.Status);
    }

    private static CreateOrderRequest BuildRequest(string customerId, int quantity, string sku, decimal unitPrice, string region) =>
        new(
            CustomerId: customerId,
            CustomerEmail: "sdet@enterprise.io",
            CustomerTier: "ENTERPRISE",
            PaymentMethod: "WIRE_TRANSFER",
            Currency: "USD",
            Address: new AddressDto("100 Cloud Way", "New York", "NY", "10001", "USA"),
            Items: [new OrderItemRequestDto(sku, $"Product {sku}", quantity, unitPrice, region)]);

    private async Task SendCreateOrderAsync(CreateOrderRequest payload, string correlationId)
    {
        var (status, orderId, body, echoedCorrelation) = await api.PostOrderRawAsync(payload, correlationId);
        context.LastStatusCode = status;
        context.LastOrderId = orderId;
        context.LastResponseBody = body;
        context.LastResponseCorrelationHeader = echoedCorrelation;
    }
}
