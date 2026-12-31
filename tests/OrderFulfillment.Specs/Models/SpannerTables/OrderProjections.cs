namespace OrderFulfillment.Specs.Models.SpannerTables;

internal sealed record OrderSummary(decimal TotalAmount, long LineItemCount);
internal sealed record RowCount(long Total);
internal sealed record OrderTrace(string OrderCorrelationId, string ReservationCorrelationId);
