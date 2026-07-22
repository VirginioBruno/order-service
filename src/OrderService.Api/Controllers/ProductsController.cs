using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderService.Api.Contracts;
using OrderService.Infrastructure.Persistence;

namespace OrderService.Api.Controllers;

[ApiController]
[Route("api/products")]
public sealed class ProductsController(OrderServiceDbContext dbContext) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> List(CancellationToken cancellationToken)
    {
        var products = await dbContext.Products.AsNoTracking()
            .OrderBy(product => product.Name)
            .Select(product => new ProductResponse(product.Id, product.Name, product.Description, product.Price, product.StockQuantity))
            .ToListAsync(cancellationToken);
        return Ok(products);
    }
}
