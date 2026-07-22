namespace OrderService.Domain.Exceptions;

public sealed class InsufficientStockException : DomainException
{
    public Guid ProductId { get; }
    public int Requested { get; }
    public int Available { get; }

    public InsufficientStockException(Guid productId, int requested, int available)
        : base($"Cannot reserve {requested} unit(s) of product '{productId}'; only {available} in stock.")
    {
        ProductId = productId;
        Requested = requested;
        Available = available;
    }
}
