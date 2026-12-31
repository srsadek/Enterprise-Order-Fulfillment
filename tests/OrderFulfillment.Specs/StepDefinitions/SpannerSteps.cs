using Google.Cloud.Spanner.Data;
using OrderFulfillment.Specs.Database;

namespace OrderFulfillment.Specs.StepDefinitions;

[Binding]
public sealed class SpannerSteps(OrderTestContext context, SpannerQueryRunner db)
{
    /// <summary>Verifies the stored order total and number of line items.</summary>
    [Then(@"Spanner should contain the order with (\d+) interleaved line item and total ([\d.]+)")]
    public async Task ThenSpannerShouldContainOrderWithLineItemsAndTotal(int expectedLines, decimal expectedTotal)
    {
        Assert.False(string.IsNullOrWhiteSpace(context.LastOrderId));

        var summary = (await db.QueryAsync<OrderSummary>(
            @"SELECT TotalAmount,
                     (SELECT COUNT(*) FROM OrderItems WHERE OrderId = @orderId) AS LineItemCount
              FROM Orders WHERE OrderId = @orderId",
            new SpannerParameterCollection { { "orderId", SpannerDbType.String, context.LastOrderId } })).SingleOrDefault();
        Assert.NotNull(summary);
        Assert.Equal(expectedLines, summary.LineItemCount);
        Assert.Equal(expectedTotal, summary.TotalAmount);
    }

    /// <summary>Checks that duplicate delivery produced a single reservation.</summary>
    [Then("the order should have one reservation")]
    public void ThenTheOrderShouldHaveOneReservation()
    {
        Assert.NotNull(context.LastOrderStatus);
        Assert.Single(context.LastOrderStatus.Reservations);
    }

    /// <summary>Counts stored orders for the current submission.</summary>
    [Then(@"Spanner should contain (\d+) orders? for that correlationId")]
    public async Task ThenSpannerShouldContainOrdersCountForCorrelationId(long expectedCount)
    {
        Assert.False(string.IsNullOrWhiteSpace(context.LastCorrelationId));

        var count = await GetOrderCountByCorrelationIdAsync(context.LastCorrelationId);
        Assert.Equal(expectedCount, count);
    }

    /// <summary>Counts stored orders for the malformed message separately from the valid order.</summary>
    [Then(@"Spanner should contain (\d+) Orders rows for the poison correlationId")]
    public async Task ThenSpannerShouldContainOrdersCountForPoisonCorrelationId(long expectedCount)
    {
        Assert.False(string.IsNullOrWhiteSpace(context.PoisonCorrelationId));

        var count = await GetOrderCountByCorrelationIdAsync(context.PoisonCorrelationId);
        Assert.Equal(expectedCount, count);
    }

    /// <summary>Checks that the order and its reservation carry the original correlation ID.</summary>
    [Then("the order and its reservation should have the original correlation ID")]
    public async Task ThenCorrelationIdIsPreserved()
    {
        Assert.NotNull(context.LastOrderId);
        Assert.NotNull(context.LastCorrelationId);

        var rows = await db.QueryAsync<OrderTrace>(
            @"SELECT o.CorrelationId AS OrderCorrelationId, r.CorrelationId AS ReservationCorrelationId
              FROM Orders o
              JOIN InventoryReservations r ON r.OrderId = o.OrderId
              WHERE o.OrderId = @orderId",
            new SpannerParameterCollection { { "orderId", SpannerDbType.String, context.LastOrderId } });

        var trace = Assert.Single(rows);
        Assert.Equal(context.LastCorrelationId, trace.OrderCorrelationId);
        Assert.Equal(context.LastCorrelationId, trace.ReservationCorrelationId);
    }

    private async Task<long> GetOrderCountByCorrelationIdAsync(string correlationId) =>
        (await db.QueryAsync<RowCount>(
            "SELECT COUNT(*) AS Total FROM Orders WHERE CorrelationId = @correlationId",
            new SpannerParameterCollection { { "correlationId", SpannerDbType.String, correlationId } })).Single().Total;
}
