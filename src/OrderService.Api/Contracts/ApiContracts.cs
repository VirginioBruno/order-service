using System.ComponentModel.DataAnnotations;
using OrderService.Domain.Enums;

namespace OrderService.Api.Contracts;

public sealed record RegisterRequest(
    [Required, EmailAddress, MaxLength(320)] string Email,
    [Required, MinLength(8), MaxLength(128)] string Password);

public sealed record LoginRequest(
    [Required, EmailAddress, MaxLength(320)] string Email,
    [Required] string Password);

public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed record ProductResponse(Guid Id, string Name, string Description, decimal Price, int StockQuantity);

public sealed record CreateOrderRequest(
    [Required, MinLength(1)] IReadOnlyList<CreateOrderItemRequest> Items);

public sealed record CreateOrderItemRequest(
    [Required] Guid ProductId,
    [Range(1, int.MaxValue)] int Quantity);

public sealed record UpdateOrderStatusRequest(OrderStatus Status);

public sealed record OrderItemResponse(Guid ProductId, int Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record OrderResponse(
    Guid Id,
    Guid CustomerId,
    OrderStatus Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    IReadOnlyList<OrderItemResponse> Items);

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
