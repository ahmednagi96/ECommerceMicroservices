using BuildingBlocks.Contracts.Basket;
using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Sagas;
using Wolverine.Tracking;

namespace Ordering.API.IntegrationTests.Messaging;

[Collection(nameof(OrderingApiCollection))]
public class BasketCheckedOutTests(OrderingApiFactory factory)
{
    private static BasketCheckedOutIntegrationEvent NewCheckout(Guid productId) =>
        new($"user-{Guid.NewGuid()}",
            "EGP",
            new CheckoutAddress("Tahrir St", "Cairo", "Egypt", "11511"),
            [new CheckoutItem(productId, "Phone", 100m, 2)]);

    [Fact]
    public async Task Checkout_CreatesOrder_StartsSaga_AndAsksCatalogToReserveStock()
    {
        var ct = TestContext.Current.CancellationToken;
        var productId = Guid.NewGuid();
        var checkout = NewCheckout(productId);

        // Act
        var session = await factory.RunMessageAsync(checkout);

        // Assert 1: the command to Catalog
        var reserve = session.Sent.SingleMessage<ReserveStockCommand>();
        var item = Assert.Single(reserve.Items);
        Assert.Equal(productId, item.ProductId);
        Assert.Equal(2, item.Quantity);

        // Assert 2: the 2-minute alarm, for the same order
        var alarm = session.Scheduled.SingleMessage<ReserveStockTimeout>();
        Assert.Equal(reserve.OrderId, alarm.OrderId);

        // Assert 3: the order and the saga row are in the database
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        var order = await db.Orders.SingleAsync(o => o.CheckoutId == checkout.Id, ct);
        Assert.Equal(reserve.OrderId, order.Id.Value);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.True(await db.Set<OrderSaga>().AnyAsync(s => s.Id == order.Id.Value, ct));
    }

    [Fact]
    public async Task SameCheckoutTwice_CreatesOneOrder_AndSendsNothingTheSecondTime()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = NewCheckout(Guid.NewGuid());

        // Act: the same message arrives twice (RabbitMQ redelivery)
        await factory.RunMessageAsync(checkout);
        var second = await factory.RunMessageAsync(checkout);

        // Assert: the second time did nothing
        Assert.Empty(second.Sent.MessagesOf<ReserveStockCommand>());
        Assert.Empty(second.Scheduled.MessagesOf<ReserveStockTimeout>());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        Assert.Equal(1, await db.Orders.CountAsync(o => o.CheckoutId == checkout.Id, ct));
    }
}