using System.Net;
using BuildingBlocks.Authentication;
using BuildingBlocks.Contracts.Basket;
using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Sagas;
using Wolverine.Tracking;

namespace Ordering.API.IntegrationTests.Messaging;

[Collection(nameof(OrderingApiCollection))]
public class OrderSagaTests(OrderingApiFactory factory)
{
    // Arrange helper: a real checkout -> order (Pending) + saga + alarm
    private async Task<(Guid OrderId, ITrackedSession Session)> StartCheckoutAsync()
    {
        var checkout = new BasketCheckedOutIntegrationEvent(
            $"user-{Guid.NewGuid()}",
            "EGP",
            new CheckoutAddress("Tahrir St", "Cairo", "Egypt", "11511"),
            [new CheckoutItem(Guid.NewGuid(), "Phone", 100m, 1)]);

        var session = await factory.RunMessageAsync(checkout);
        var orderId = session.Sent.SingleMessage<ReserveStockCommand>().OrderId;
        return (orderId, session);
    }

    private async Task<OrderStatus> StatusOfAsync(Guid orderId) =>
        (await factory.FindOrderAsync(new OrderId(orderId)))!.Status;

    private async Task<bool> SagaExistsAsync(Guid orderId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        return await db.Set<OrderSaga>().AnyAsync(s => s.Id == orderId);
    }

    [Fact]
    public async Task StockReserved_ConfirmsOrder_AndEndsSaga()
    {
        var (orderId, _) = await StartCheckoutAsync();

        var session = await factory.RunMessageAsync(new StockReservedIntegrationEvent(orderId));

        Assert.Equal(OrderStatus.Confirmed, await StatusOfAsync(orderId));
        Assert.False(await SagaExistsAsync(orderId));
        Assert.Empty(session.Sent.MessagesOf<ReleaseStockCommand>());
    }

    [Fact]
    public async Task StockReservationFailed_CancelsOrder_AndEndsSaga()
    {
        var (orderId, _) = await StartCheckoutAsync();

        await factory.RunMessageAsync(new StockReservationFailedIntegrationEvent(orderId, "Out of stock"));

        Assert.Equal(OrderStatus.Cancelled, await StatusOfAsync(orderId));
        Assert.False(await SagaExistsAsync(orderId));
    }

    [Fact]
    public async Task NoReplyFromCatalog_AlarmRings_CancelsOrder()
    {
        var (orderId, checkoutSession) = await StartCheckoutAsync();

        // Time machine: ring the 2-minute alarm right now
        var played = await checkoutSession.PlayScheduledMessagesAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(orderId, played.Executed.SingleMessage<ReserveStockTimeout>().OrderId);
        Assert.Equal(OrderStatus.Cancelled, await StatusOfAsync(orderId));
        Assert.False(await SagaExistsAsync(orderId));
    }

    [Fact]
    public async Task LateStockReserved_AfterAlarm_ReleasesTheStock()
    {
        var (orderId, checkoutSession) = await StartCheckoutAsync();
        await checkoutSession.PlayScheduledMessagesAsync(TimeSpan.FromSeconds(30));

        // Catalog's reply finally arrives, but the saga is already gone
        var late = await factory.RunMessageAsync(new StockReservedIntegrationEvent(orderId));

        Assert.Equal(orderId, late.Sent.SingleMessage<ReleaseStockCommand>().OrderId);
        Assert.Equal(OrderStatus.Cancelled, await StatusOfAsync(orderId));
    }


    [Fact]
    public async Task CustomerCancelsWhileWaiting_ThenStockReserved_ReleasesStock()
    {
        var ct = TestContext.Current.CancellationToken;
        
        var (orderId, _) = await StartCheckoutAsync();
        var order = await factory.FindOrderAsync(new OrderId(orderId));
        var buyerId = order!.BuyerId;
        var client = factory.CreateClientAs(buyerId,AppRoles.Customer);
        var response = await client.PostAsync($"/api/orders/{orderId}/cancel", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var late = await factory.RunMessageAsync(new StockReservedIntegrationEvent(orderId));
        Assert.False(await SagaExistsAsync(orderId));
        Assert.Equal(OrderStatus.Cancelled, await StatusOfAsync(orderId));
        Assert.Equal(orderId, late.Sent.SingleMessage<ReleaseStockCommand>().OrderId);
    }
}