namespace OrderFulfillment.Specs.Models.Responses;

public sealed record OrderStatusSnapshot(string OrderId, string CorrelationId, string Status, decimal TotalAmount, IReadOnlyList<OrderLineSnapshot> Items,
    IReadOnlyList<ReservationSnapshot> Reservations);

public sealed record OrderLineSnapshot(long LineNumber, string Sku, long Quantity, decimal UnitPrice, decimal LineTotal, string PreferredWarehouseRegion);

public sealed record ReservationSnapshot(string ReservationId, string Sku, string WarehouseRegion, long QuantityReserved, string Status, string? FailureReason);
