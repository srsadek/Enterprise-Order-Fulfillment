using Google.Cloud.Spanner.Data;
using Google.Cloud.Spanner.V1;
using Shared.Data.Spanner;

namespace OrderIngest.Api.Endpoints;

internal static class TestDataEndpoints
{
    internal sealed record StockSeed(string Sku, string Region, long AvailableQuantity);
    internal sealed record OrderSeed(string OrderId, string CorrelationId, decimal TotalAmount);

    /// <summary>Registers fixture routes only in development or testing with a configured Spanner emulator.</summary>
    public static void MapTestDataEndpoints(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
            return;

        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPANNER_EMULATOR_HOST")))
            return;

        var group = app.MapGroup("/test-data");
        group.MapPost("/stock", SeedStock);
        group.MapPost("/orders", SeedOrder);
    }

    private static async Task<IResult> SeedStock(StockSeed seed, ISpannerDbExecutor db, CancellationToken ct)
    {
        var (sku, region, availableQuantity) = seed;
        if (string.IsNullOrWhiteSpace(sku) || string.IsNullOrWhiteSpace(region) || availableQuantity < 0)
            return Results.BadRequest();

        await db.InsertAsync(
            "InventoryStock",
            new SpannerParameterCollection
            {
                { "Sku", SpannerDbType.String, sku },
                { "WarehouseRegion", SpannerDbType.String, region },
                { "ProductName", SpannerDbType.String, $"Flash Sale Item {sku}" },
                { "AvailableQuantity", SpannerDbType.Int64, availableQuantity },
                { "ReservedQuantity", SpannerDbType.Int64, 0L },
                { "UpdatedAtUtc", SpannerDbType.Timestamp, DateTime.UtcNow }
            }, ct: ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SeedOrder(OrderSeed seed, ISpannerDbExecutor db, CancellationToken ct)
    {
        var (orderId, correlationId, totalAmount) = seed;
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(correlationId) || totalAmount < 0)
            return Results.BadRequest();

        var now = DateTime.UtcNow;
        await db.InsertAsync(
            "Orders",
            new SpannerParameterCollection
            {
                { "OrderId", SpannerDbType.String, orderId },
                { "CorrelationId", SpannerDbType.String, correlationId },
                { "CustomerId", SpannerDbType.String, "CUST-DUP-CONF" },
                { "CustomerEmail", SpannerDbType.String, "direct@enterprise.io" },
                { "CustomerTier", SpannerDbType.String, "ENTERPRISE" },
                { "PaymentMethod", SpannerDbType.String, "WIRE_TRANSFER" },
                { "Currency", SpannerDbType.String, "USD" },
                { "Subtotal", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(totalAmount, LossOfPrecisionHandling.Throw) },
                { "TaxAmount", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(0m, LossOfPrecisionHandling.Throw) },
                { "TotalAmount", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(totalAmount, LossOfPrecisionHandling.Throw) },
                { "ShippingStreet", SpannerDbType.String, "100 Cloud Way" },
                { "ShippingCity", SpannerDbType.String, "New York" },
                { "ShippingState", SpannerDbType.String, "NY" },
                { "ShippingPostalCode", SpannerDbType.String, "10001" },
                { "ShippingCountry", SpannerDbType.String, "USA" },
                { "Status", SpannerDbType.String, "ORDER_CREATED" },
                { "SubmittedAtUtc", SpannerDbType.Timestamp, now },
                { "ProcessedAtUtc", SpannerDbType.Timestamp, now }
            }, ct: ct);
        return Results.NoContent();
    }
}
