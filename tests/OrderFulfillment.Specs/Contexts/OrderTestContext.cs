namespace OrderFulfillment.Specs.Contexts;

public sealed class OrderTestContext
{
    public int LastStatusCode { get; set; }
    public string? LastResponseBody { get; set; }
    public string? LastResponseCorrelationHeader { get; set; }
    public string? LastOrderId { get; set; }
    public string? LastCorrelationId { get; set; }
    public string? PoisonCorrelationId { get; set; }
    public OrderStatusSnapshot? LastOrderStatus { get; set; }
    public List<string> ConcurrentOrderIds { get; } = [];
    public Dictionary<string, StockSnapshot> InitialStockSnapshots { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Identifies a stock snapshot by SKU and warehouse region.</summary>
    public static string StockKey(string sku, string region) => $"{sku}::{region}";
}
