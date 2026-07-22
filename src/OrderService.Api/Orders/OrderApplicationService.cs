using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderService.Api.Contracts;
using OrderService.Api.Exceptions;
using OrderService.Domain.Entities;
using OrderService.Domain.Enums;
using OrderService.Domain.Orders;
using OrderService.Infrastructure.Persistence;

namespace OrderService.Api.Orders;

public sealed record CreateOrderResult(OrderResponse Order, bool Created);

public sealed class OrderApplicationService(OrderServiceDbContext dbContext)
{
    public async Task<CreateOrderResult> CreateAsync(
        Guid customerId,
        string idempotencyKey,
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("The Idempotency-Key header is required.", nameof(idempotencyKey));
        if (idempotencyKey.Trim().Length > 200)
            throw new ArgumentException("The Idempotency-Key header cannot exceed 200 characters.", nameof(idempotencyKey));
        ArgumentNullException.ThrowIfNull(request.Items);
        if (request.Items.Count == 0)
            throw new ArgumentException("An order must contain at least one item.", nameof(request));
        if (request.Items.Any(item => item.ProductId == Guid.Empty || item.Quantity <= 0))
            throw new ArgumentException("Every item requires a product ID and a positive quantity.", nameof(request));
        if (request.Items.GroupBy(item => item.ProductId).Any(group => group.Count() > 1))
            throw new ArgumentException("An order cannot contain duplicate products.", nameof(request));

        idempotencyKey = idempotencyKey.Trim();
        var requestHash = ComputeRequestHash(request.Items);
        var existing = await FindByIdempotencyKeyAsync(customerId, idempotencyKey, cancellationToken);
        if (existing is not null)
            return ResolveReplay(existing, requestHash);

        var productIds = request.Items.Select(item => item.ProductId).ToArray();
        var products = await dbContext.Products
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var missingProduct = productIds.FirstOrDefault(id => !products.ContainsKey(id));
        if (missingProduct != Guid.Empty)
            throw new ResourceNotFoundException($"Product '{missingProduct}' was not found.");

        var lines = new List<OrderLine>(request.Items.Count);
        foreach (var item in request.Items)
        {
            var product = products[item.ProductId];
            product.DecreaseStock(item.Quantity);
            lines.Add(new OrderLine(product.Id, item.Quantity, product.Price));
        }

        var order = Order.Create(customerId, idempotencyKey, requestHash, lines);
        dbContext.Orders.Add(order);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return new CreateOrderResult(Map(order), true);
        }
        catch (DbUpdateConcurrencyException)
        {
            return await ResolveFailedCreateAsync(customerId, idempotencyKey, requestHash, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
               {
                   SqlState: PostgresErrorCodes.UniqueViolation,
                   ConstraintName: "IX_Orders_CustomerId_IdempotencyKey"
               })
        {
            return await ResolveFailedCreateAsync(customerId, idempotencyKey, requestHash, cancellationToken);
        }
    }

    public async Task<OrderResponse> GetAsync(Guid id, Guid customerId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = dbContext.Orders.AsNoTracking().Include(order => order.Items).Where(order => order.Id == id);
        if (!isAdmin)
            query = query.Where(order => order.CustomerId == customerId);

        var order = await query.SingleOrDefaultAsync(cancellationToken)
            ?? throw new ResourceNotFoundException($"Order '{id}' was not found.");
        return Map(order);
    }

    public async Task<PagedResponse<OrderResponse>> ListAsync(
        Guid customerId,
        bool isAdmin,
        int page,
        int pageSize,
        OrderStatus? status,
        string sortBy,
        string sortDirection,
        CancellationToken cancellationToken)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            throw new ArgumentException("Page must be at least 1 and pageSize must be between 1 and 100.");
        if (!string.Equals(sortBy, "createdAt", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(sortBy, "totalAmount", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("sortBy must be 'createdAt' or 'totalAmount'.");
        if (!string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("sortDirection must be 'asc' or 'desc'.");

        var query = dbContext.Orders.AsNoTracking().AsQueryable();
        if (!isAdmin)
            query = query.Where(order => order.CustomerId == customerId);
        if (status.HasValue)
            query = query.Where(order => order.Status == status.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var ascending = string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        query = string.Equals(sortBy, "totalAmount", StringComparison.OrdinalIgnoreCase)
            ? ascending
                ? query.OrderBy(order => order.Items.Sum(item => item.UnitPrice * item.Quantity)).ThenBy(order => order.Id)
                : query.OrderByDescending(order => order.Items.Sum(item => item.UnitPrice * item.Quantity)).ThenBy(order => order.Id)
            : ascending
                ? query.OrderBy(order => order.CreatedAt).ThenBy(order => order.Id)
                : query.OrderByDescending(order => order.CreatedAt).ThenBy(order => order.Id);

        var orders = await query.Include(order => order.Items)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResponse<OrderResponse>(orders.Select(Map).ToList(), page, pageSize, totalCount, totalPages);
    }

    public async Task<OrderResponse> TransitionAsync(Guid id, OrderStatus status, CancellationToken cancellationToken)
    {
        if (status is OrderStatus.Created or OrderStatus.Cancelled)
            throw new ArgumentException("The status endpoint accepts Paid, Shipped, or Delivered.", nameof(status));

        var order = await dbContext.Orders.Include(entity => entity.Items).SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken)
            ?? throw new ResourceNotFoundException($"Order '{id}' was not found.");
        order.TransitionTo(status);
        await SaveWithConcurrencyHandlingAsync(cancellationToken);
        return Map(order);
    }

    public async Task<OrderResponse> CancelAsync(Guid id, Guid customerId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = dbContext.Orders.Include(order => order.Items).Where(order => order.Id == id);
        if (!isAdmin)
            query = query.Where(order => order.CustomerId == customerId);
        var order = await query.SingleOrDefaultAsync(cancellationToken)
            ?? throw new ResourceNotFoundException($"Order '{id}' was not found.");

        order.Cancel();
        var productIds = order.Items.Select(item => item.ProductId).ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id)).ToDictionaryAsync(product => product.Id, cancellationToken);
        foreach (var item in order.Items)
            products[item.ProductId].IncreaseStock(item.Quantity);

        await SaveWithConcurrencyHandlingAsync(cancellationToken);
        return Map(order);
    }

    private async Task<CreateOrderResult> ResolveFailedCreateAsync(Guid customerId, string key, string requestHash, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        var existing = await FindByIdempotencyKeyAsync(customerId, key, cancellationToken);
        if (existing is not null)
            return ResolveReplay(existing, requestHash);
        throw new ConflictException("Inventory changed while the order was being placed. Retry with the same idempotency key.");
    }

    private async Task<Order?> FindByIdempotencyKeyAsync(Guid customerId, string key, CancellationToken cancellationToken) =>
        await dbContext.Orders.AsNoTracking().Include(order => order.Items)
            .SingleOrDefaultAsync(order => order.CustomerId == customerId && order.IdempotencyKey == key, cancellationToken);

    private static CreateOrderResult ResolveReplay(Order existing, string requestHash)
    {
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(existing.RequestHash), Encoding.UTF8.GetBytes(requestHash)))
            throw new ConflictException("This idempotency key was already used with a different request.");
        return new CreateOrderResult(Map(existing), false);
    }

    private async Task SaveWithConcurrencyHandlingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("The order or inventory changed concurrently. Reload and retry.");
        }
    }

    private static string ComputeRequestHash(IEnumerable<CreateOrderItemRequest> items)
    {
        var canonical = string.Join('|', items.OrderBy(item => item.ProductId).Select(item => $"{item.ProductId:N}:{item.Quantity}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static OrderResponse Map(Order order) => new(
        order.Id,
        order.CustomerId,
        order.Status,
        order.CreatedAt,
        order.TotalAmount,
        order.Items.Select(item => new OrderItemResponse(
            item.ProductId,
            item.Quantity,
            item.UnitPrice,
            item.UnitPrice * item.Quantity)).ToList());
}
