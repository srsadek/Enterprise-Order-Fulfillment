namespace Shared.Contracts.Events;

public record OrderCancelledEvent(string OrderId, string CorrelationId, string Reason, DateTime CancelledAtUtc);
