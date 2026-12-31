namespace OrderFulfillment.Specs.Models.SpannerTables;

public sealed record StockSnapshot(string Sku, string WarehouseRegion, long AvailableQuantity, long ReservedQuantity);
