namespace OrderService.Domain.Orders;

/// <summary>Input to <c>Order.Create</c> — a requested product/quantity/price before it becomes an OrderItem.</summary>
public sealed record OrderLine(Guid ProductId, int Quantity, decimal UnitPrice);
