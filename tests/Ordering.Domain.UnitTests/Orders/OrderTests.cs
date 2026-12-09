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

    [Fact]
    public void AddItem_SameProductTwice_MergesQuantity()
    {
        // Arrange
        var order = NewPendingOrder();
        var productId = Guid.NewGuid();

        // Act
        order.AddItem(productId, "Phone", Money.Of(100, "EGP"), 1);
        order.AddItem(productId, "Phone", Money.Of(100, "EGP"), 2);

        // Assert
        var item = Assert.Single(order.Items);
        Assert.Equal(3, item.Quantity);
        Assert.Equal(Money.Of(300, "EGP"), order.Total);
    }
   [Fact]
    public void AddItem_SameProductWithDifferentPrice_Throws()
    {
        var order = NewPendingOrder();
        var productId = Guid.NewGuid();
        order.AddItem(productId, "Phone", Money.Of(100, "EGP"), 1);

        Assert.Throws<DomainException>(() =>
            order.AddItem(productId, "Phone", Money.Of(150, "EGP"), 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_NonPositiveQuantity_Throws(int quantity)
    {
        var order = NewPendingOrder();
        Assert.Throws<DomainException>(() =>
            order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "EGP"), quantity));
    }

    [Fact]
    public void AddItem_AfterConfirm_Throws()
    {
        var order = NewPendingOrder();
        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "EGP"), 1);
        order.Confirm();
        Assert.Throws<DomainException>(() =>
            order.AddItem(Guid.NewGuid(), "Case", Money.Of(20, "EGP"), 1));
    }

    [Fact]
    public void Confirm_Twice_Throws()
    {
        var order = NewPendingOrder();
        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "EGP"), 1);
        order.Confirm();

        Assert.Throws<DomainException>(() => order.Confirm());
    }

    [Fact]
    public void Cancel_PendingOrder_RaisesCancelledEvent()
    {
        var order = NewPendingOrder();

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        var domainEvent = Assert.Single(order.DomainEvents);
        Assert.IsType<OrderCancelledDomainEvent>(domainEvent);
    }

    [Fact]
    public void Cancel_Twice_RaisesOnlyOneEvent()
    {
        var order = NewPendingOrder();

        order.Cancel();
        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Single(order.DomainEvents);
    }

}