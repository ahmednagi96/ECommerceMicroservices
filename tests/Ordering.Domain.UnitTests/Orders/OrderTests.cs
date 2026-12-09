using Ordering.Domain.Exceptions;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.ValueObjects;

namespace Ordering.Domain.UnitTests.Orders;

public class OrderTests
{
    private static Order NewPendingOrder(string currency = "EGP") =>
        Order.Create(
            "user-1",
            Address.Create("Tahrir St", "Cairo", "Egypt", "11511"),
            currency);

    [Fact]
    public void Confirm_EmptyOrder_Throws()
    {
        // Arrange
        var order = NewPendingOrder();

        // Act + Assert
        var ex = Assert.Throws<DomainException>(() => order.Confirm());
        Assert.Equal("Cannot confirm an empty order.", ex.Message);
    }

    [Fact]
    public void Confirm_OrderWithItems_BecomesConfirmed_AndRaisesEvent()
    {
        // Arrange
        var order = NewPendingOrder();
        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "EGP"), 2);

        // Act
        order.Confirm();

        // Assert
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        var domainEvent = Assert.Single(order.DomainEvents);
        var confirmed = Assert.IsType<OrderConfirmedDomainEvent>(domainEvent);
        Assert.Equal(200m, confirmed.Total.Amount);
    }
    [Fact]
    public void Create_LowercaseCurrency_IsNormalized_SoItemsCanBeAdded()
    {
        // Arrange
        var order = NewPendingOrder("egp");
        // Act
        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "egp"), 1);

        // Assert
        Assert.Equal("EGP", order.Currency);
        Assert.Single(order.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("EG")]
    [InlineData("EGPX")]
    public void Create_InvalidCurrency_Throws(string currency)
    {
        Assert.Throws<DomainException>(() => NewPendingOrder(currency));
    }
}