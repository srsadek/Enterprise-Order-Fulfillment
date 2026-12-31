using System.Text.Json;

namespace OrderFulfillment.Specs.StepDefinitions;

[Binding]
public sealed class PubSubSteps(OrderTestContext context, PubSubClient pubSubAudit)
{
    /// <summary>Sends the same submission twice with identical order and correlation IDs.</summary>
    [When(@"I publish the exact same OrderSubmittedEvent twice to ""orders-submitted"" for (\d+) units? of ""(.*)"" at ([\d.]+) in ""(.*)""")]
    public async Task WhenIPublishDuplicateOrderSubmittedEventTwice(int quantity, string sku, decimal unitPrice, string region)
    {
        var orderId = $"ORD-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
        var correlationId = $"e2e-dup-{Guid.NewGuid():N}"[..22];
        var subtotal = quantity * unitPrice;
        var tax = Math.Round(subtotal * 0.08m, 2);

        context.LastOrderId = orderId;
        context.LastCorrelationId = correlationId;

        var submittedEvent = new OrderSubmittedEvent(
            OrderId: orderId,
            CorrelationId: correlationId,
            CustomerId: "CUST-DUP",
            CustomerEmail: "orders@example.com",
            CustomerTier: "ENTERPRISE",
            PaymentMethod: "WIRE_TRANSFER",
            Currency: "USD",
            Subtotal: subtotal,
            TaxAmount: tax,
            TotalAmount: subtotal + tax,
            Address: new AddressDto("100 Cloud Way", "New York", "NY", "10001", "USA"),
            Items: [new OrderItemRequestDto(sku, $"Product {sku}", quantity, unitPrice, region)],
            SubmittedAtUtc: DateTime.UtcNow);

        var json = JsonSerializer.Serialize(submittedEvent);
        var attributes = new Dictionary<string, string>
        {
            { "eventType", nameof(OrderSubmittedEvent) },
            { "orderId", orderId },
            { "correlationId", correlationId }
        };

        await pubSubAudit.PublishRawMessageAsync(json, attributes);
        await pubSubAudit.PublishRawMessageAsync(json, attributes);
    }

    /// <summary>Sends invalid JSON with a unique correlation ID for the dead-letter check.</summary>
    [When(@"I publish a malformed JSON payload to ""orders-submitted"" with a unique correlationId")]
    public async Task WhenIPublishMalformedJsonPayload()
    {
        var correlationId = $"e2e-dlq-{Guid.NewGuid():N}"[..20];
        context.PoisonCorrelationId = correlationId;

        var attributes = new Dictionary<string, string>
        {
            { "eventType", nameof(OrderSubmittedEvent) },
            { "orderId", "ORD-POISON-001" },
            { "correlationId", correlationId }
        };

        await pubSubAudit.PublishRawMessageAsync("{ invalid-json-payload !!!", attributes);
    }

    /// <summary>Checks that the rejected event identifies the malformed submission and its parsing error.</summary>
    [Then(@"an OrderRejectedEvent for that correlationId should appear on the DLQ audit subscription")]
    public async Task ThenAnOrderRejectedEventShouldAppearOnDlq()
    {
        Assert.False(string.IsNullOrWhiteSpace(context.PoisonCorrelationId));

        var rejected = await pubSubAudit.WaitForDlqMessageAsync(TestConfig.AuditSubscription, context.PoisonCorrelationId);
        Assert.NotNull(rejected);

        Assert.Equal(context.PoisonCorrelationId, rejected.CorrelationId);
        Assert.Contains("JSON deserialization error", rejected.Reason);
    }
}
