using FluentAssertions;
using OrderService.Domain.Enums;
using OrderService.Domain.Orders;

namespace OrderService.Tests.Domain;

public sealed class OrderStateMachineTests
{
    public static TheoryData<OrderStatus, OrderStatus> ValidTransitions => new()
    {
        { OrderStatus.Created, OrderStatus.Paid },
        { OrderStatus.Created, OrderStatus.Cancelled },
        { OrderStatus.Paid, OrderStatus.Shipped },
        { OrderStatus.Paid, OrderStatus.Cancelled },
        { OrderStatus.Shipped, OrderStatus.Delivered }
    };

    [Theory]
    [MemberData(nameof(ValidTransitions))]
    public void CanTransition_returns_true_for_valid_transition(OrderStatus from, OrderStatus to) =>
        OrderStateMachine.CanTransition(from, to).Should().BeTrue();

    [Fact]
    public void CanTransition_returns_false_for_every_other_transition()
    {
        var valid = ValidTransitions.Select(row => ((OrderStatus)row[0], (OrderStatus)row[1])).ToHashSet();
        foreach (var from in Enum.GetValues<OrderStatus>())
        foreach (var to in Enum.GetValues<OrderStatus>())
            if (!valid.Contains((from, to)))
                OrderStateMachine.CanTransition(from, to).Should().BeFalse($"{from} to {to} is not allowed");
    }
}
