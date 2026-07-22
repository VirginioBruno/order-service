using FluentAssertions;
using OrderService.Domain.Entities;
using OrderService.Domain.Enums;
using OrderService.Domain.Exceptions;
using OrderService.Domain.Orders;

namespace OrderService.Tests.Domain;

public sealed class OrderTests
{
    private static readonly Guid ProductId = Guid.NewGuid();

    [Fact]
    public void Create_captures_items_and_calculates_total()
    {
        var order = Order.Create(Guid.NewGuid(), "key", new string('A', 64), [new OrderLine(ProductId, 2, 12.50m)]);

        order.Status.Should().Be(OrderStatus.Created);
        order.Items.Should().ContainSingle();
        order.TotalAmount.Should().Be(25m);
    }

    [Fact]
    public void Create_rejects_duplicate_products()
    {
        var action = () => Order.Create(Guid.NewGuid(), "key", new string('A', 64),
            [new OrderLine(ProductId, 1, 10m), new OrderLine(ProductId, 2, 10m)]);

        action.Should().Throw<ArgumentException>().WithMessage("*duplicate products*");
    }

    [Fact]
    public void Create_rejects_null_or_empty_lines()
    {
        var nullAction = () => Order.Create(Guid.NewGuid(), "key", new string('A', 64), null!);
        var emptyAction = () => Order.Create(Guid.NewGuid(), "key", new string('A', 64), []);

        nullAction.Should().Throw<ArgumentNullException>();
        emptyAction.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Lifecycle_allows_happy_path()
    {
        var order = CreateOrder();

        order.MarkAsPaid();
        order.MarkAsShipped();
        order.MarkAsDelivered();

        order.Status.Should().Be(OrderStatus.Delivered);
    }

    [Theory]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Cancel_rejects_non_cancellable_statuses(OrderStatus status)
    {
        var order = CreateOrder();
        order.MarkAsPaid();
        order.MarkAsShipped();
        if (status == OrderStatus.Delivered)
            order.MarkAsDelivered();

        var action = order.Cancel;
        action.Should().Throw<InvalidOrderTransitionException>();
    }

    private static Order CreateOrder() =>
        Order.Create(Guid.NewGuid(), "key", new string('A', 64), [new OrderLine(ProductId, 1, 10m)]);
}
