using System.Text.Json;
using Google.Cloud.Spanner.Data;
using Google.Cloud.Spanner.V1;
using Shared.Contracts.Constants;
using Shared.Contracts.Events;
using Shared.Data.Spanner;

namespace OrderProcessor.Worker.Repositories;

public sealed class SpannerOrderRepository(ISpannerDbExecutor db)
{
    /// <summary>Commits a new order, its items and its pending confirmation together. Returns false for an existing order ID.</summary>
    public Task<bool> SaveOrderIfNotExistsAsync(OrderSubmittedEvent orderEvent, OrderConfirmedEvent confirmedEvent, CancellationToken ct)
    {
        return db.ExecuteInTransactionAsync(async tx =>
        {
            // A replay can arrive after the published outbox row expires.
            // Check the durable order ID inside the same transaction as the inserts.
            var existingOrderId = await db.QuerySingleOrDefaultAsync(
                "SELECT OrderId FROM Orders WHERE OrderId = @orderId",
                r => r.GetFieldValue<string>("OrderId"),
                new SpannerParameterCollection { { "orderId", SpannerDbType.String, orderEvent.OrderId } },
                tx, ct);

            if (existingOrderId is not null)
                return false; // Already persisted

            var now = DateTime.UtcNow;

            // 2. Insert parent Order row
            await db.InsertAsync("Orders", new SpannerParameterCollection
            {
                { "OrderId", SpannerDbType.String, orderEvent.OrderId },
                { "CorrelationId", SpannerDbType.String, orderEvent.CorrelationId },
                { "CustomerId", SpannerDbType.String, orderEvent.CustomerId },
                { "CustomerEmail", SpannerDbType.String, orderEvent.CustomerEmail },
                { "CustomerTier", SpannerDbType.String, orderEvent.CustomerTier },
                { "PaymentMethod", SpannerDbType.String, orderEvent.PaymentMethod },
                { "Currency", SpannerDbType.String, orderEvent.Currency },
                { "Subtotal", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(orderEvent.Subtotal, LossOfPrecisionHandling.Throw) },
                { "TaxAmount", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(orderEvent.TaxAmount, LossOfPrecisionHandling.Throw) },
                { "TotalAmount", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(orderEvent.TotalAmount, LossOfPrecisionHandling.Throw) },
                { "ShippingStreet", SpannerDbType.String, orderEvent.Address.Street },
                { "ShippingCity", SpannerDbType.String, orderEvent.Address.City },
                { "ShippingState", SpannerDbType.String, orderEvent.Address.State },
                { "ShippingPostalCode", SpannerDbType.String, orderEvent.Address.PostalCode },
                { "ShippingCountry", SpannerDbType.String, orderEvent.Address.Country },
                { "Status", SpannerDbType.String, "ORDER_CREATED" },
                { "SubmittedAtUtc", SpannerDbType.Timestamp, orderEvent.SubmittedAtUtc },
                { "ProcessedAtUtc", SpannerDbType.Timestamp, now }
            }, tx, ct);

            // 3. Insert interleaved OrderItems rows
            long lineNumber = 1;
            foreach (var item in orderEvent.Items)
            {
                var lineTotal = item.UnitPrice * item.Quantity;

                await db.InsertAsync("OrderItems", new SpannerParameterCollection
                {
                    { "OrderId", SpannerDbType.String, orderEvent.OrderId },
                    { "LineNumber", SpannerDbType.Int64, lineNumber++ },
                    { "Sku", SpannerDbType.String, item.Sku },
                    { "ProductName", SpannerDbType.String, item.ProductName },
                    { "Quantity", SpannerDbType.Int64, item.Quantity },
                    { "UnitPrice", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(item.UnitPrice, LossOfPrecisionHandling.Throw) },
                    { "LineTotal", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(lineTotal, LossOfPrecisionHandling.Throw) },
                    { "PreferredWarehouseRegion", SpannerDbType.String, item.PreferredWarehouseRegion }
                }, tx, ct);
            }

            // Testing exposed a gap between saving the order and publishing its confirmation.
            // Commit both records together so a crash cannot leave an order without a pending event.
            var outboxId = $"OUT-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
            var payload = JsonSerializer.Serialize(confirmedEvent);

            await db.InsertAsync("OutboxMessages", new SpannerParameterCollection
            {
                { "OutboxId", SpannerDbType.String, outboxId },
                { "EventType", SpannerDbType.String, nameof(OrderConfirmedEvent) },
                { "TopicName", SpannerDbType.String, GcpTopology.OrdersConfirmedTopic },
                { "AggregateId", SpannerDbType.String, orderEvent.OrderId },
                { "CorrelationId", SpannerDbType.String, orderEvent.CorrelationId },
                { "Payload", SpannerDbType.String, payload },
                { "Status", SpannerDbType.String, "PENDING" },
                { "RetryCount", SpannerDbType.Int64, 0L },
                { "LastError", SpannerDbType.String, DBNull.Value },
                { "CreatedAtUtc", SpannerDbType.Timestamp, now },
                { "PublishedAtUtc", SpannerDbType.Timestamp, DBNull.Value }
            }, tx, ct);

            return true;
        }, ct);
    }
}
