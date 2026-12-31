namespace OrderFulfillment.Specs.Models.Events;

public sealed record OrderSubmittedEvent(string OrderId, string CorrelationId, string CustomerId, string CustomerEmail, string CustomerTier,
    string PaymentMethod, string Currency, decimal Subtotal, decimal TaxAmount, decimal TotalAmount, AddressDto Address, List<OrderItemRequestDto> Items,
    DateTime SubmittedAtUtc);

public sealed record OrderRejectedEvent(string OrderId, string CorrelationId, string Reason, string RawPayload, DateTime RejectedAtUtc);
