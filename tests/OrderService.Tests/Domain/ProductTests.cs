using FluentAssertions;
using OrderService.Domain.Entities;
using OrderService.Domain.Exceptions;

namespace OrderService.Tests.Domain;

public sealed class ProductTests
{
    [Fact]
    public void Stock_can_be_decreased_and_increased()
    {
        var product = Product.Create("Product", "Description", 10m, 5);
        product.DecreaseStock(3);
        product.IncreaseStock(2);
        product.StockQuantity.Should().Be(4);
    }

    [Fact]
    public void DecreaseStock_never_allows_overselling()
    {
        var product = Product.Create("Product", "Description", 10m, 2);
        var action = () => product.DecreaseStock(3);
        action.Should().Throw<InsufficientStockException>().Which.Available.Should().Be(2);
        product.StockQuantity.Should().Be(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Stock_operations_require_positive_quantities(int quantity)
    {
        var product = Product.Create("Product", "Description", 10m, 2);
        FluentActions.Invoking(() => product.DecreaseStock(quantity)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => product.IncreaseStock(quantity)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
