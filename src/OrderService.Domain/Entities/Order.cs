using OrderService.Domain.Enums;
using OrderService.Domain.Exceptions;
using OrderService.Domain.Orders;

namespace OrderService.Domain.Entities;

public class Order
{
    private readonly List<OrderItem> _items = [];

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public uint RowVersion { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();
    public decimal TotalAmount => _items.Sum(i => i.UnitPrice * i.Quantity);

    private Order()
    {
    }

    public static Order Create(
        Guid customerId,
        string idempotencyKey,
        string requestHash,
        IEnumerable<OrderLine> lines)
    {
        if (customerId == Guid.Empty)
            throw new ArgumentException("Customer ID is required.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));
        if (idempotencyKey.Trim().Length > 200)
            throw new ArgumentException("Idempotency key cannot exceed 200 characters.", nameof(idempotencyKey));
        if (string.IsNullOrWhiteSpace(requestHash))
            throw new ArgumentException("Request hash is required.", nameof(requestHash));
        ArgumentNullException.ThrowIfNull(lines);

        var requestedLines = lines.ToList();
        if (requestedLines.GroupBy(line => line.ProductId).Any(group => group.Count() > 1))
            throw new ArgumentException("An order cannot contain duplicate products.", nameof(lines));

        var items = requestedLines.Select(l => OrderItem.Create(l.ProductId, l.Quantity, l.UnitPrice)).ToList();
        if (items.Count == 0)
            throw new ArgumentException("An order must contain at least one item.", nameof(lines));

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey.Trim(),
            RequestHash = requestHash,
            Status = OrderStatus.Created,
            CreatedAt = DateTimeOffset.UtcNow
        };
        order._items.AddRange(items);
        return order;
    }

    public void TransitionTo(OrderStatus target)
    {
        if (!OrderStateMachine.CanTransition(Status, target))
            throw new InvalidOrderTransitionException(Status, target);

        Status = target;
    }

    public void MarkAsPaid() => TransitionTo(OrderStatus.Paid);

    public void MarkAsShipped() => TransitionTo(OrderStatus.Shipped);

    public void MarkAsDelivered() => TransitionTo(OrderStatus.Delivered);

    public void Cancel() => TransitionTo(OrderStatus.Cancelled);
}
