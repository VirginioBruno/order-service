using OrderService.Domain.Enums;

namespace OrderService.Domain.Exceptions;

public sealed class InvalidOrderTransitionException : DomainException
{
    public OrderStatus From { get; }
    public OrderStatus To { get; }

    public InvalidOrderTransitionException(OrderStatus from, OrderStatus to)
        : base($"Cannot transition order from '{from}' to '{to}'.")
    {
        From = from;
        To = to;
    }
}
