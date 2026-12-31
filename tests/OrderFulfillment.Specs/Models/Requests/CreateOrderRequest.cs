namespace OrderFulfillment.Specs.Models.Requests;

public sealed record AddressDto(string Street, string City, string State, string PostalCode, string Country);

public sealed record OrderItemRequestDto(string Sku, string ProductName, int Quantity, decimal UnitPrice, string PreferredWarehouseRegion);

public sealed record CreateOrderRequest(string CustomerId, string CustomerEmail, string CustomerTier, string PaymentMethod, string Currency,
    AddressDto Address, List<OrderItemRequestDto> Items);
