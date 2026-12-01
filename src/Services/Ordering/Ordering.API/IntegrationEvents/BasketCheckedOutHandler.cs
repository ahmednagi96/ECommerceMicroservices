using BuildingBlocks.Contracts.Basket;
using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Sagas;
using Wolverine;
using Wolverine.Attributes;

namespace Ordering.API.IntegrationEvents;

public sealed class BasketCheckedOutHandler(ILogger<BasketCheckedOutHandler> logger)
{
    [Transactional]
    public async Task<OutgoingMessages> Handle(
        BasketCheckedOutIntegrationEvent e, OrderingDbContext db, CancellationToken ct)
    {
        var messages = new OutgoingMessages();

        // 1) Same checkout again? No order, no saga, nothing to send
        if (await db.Orders.AnyAsync(o => o.CheckoutId == e.Id, ct))
        {
            logger.LogWarning("🔁 Duplicate checkout {CheckoutId} ignored", e.Id);
            return messages;   // empty bag
        }

        // 2) Contract → our domain (same as before)
        var address = Address.Create(
            e.ShippingAddress.Street, e.ShippingAddress.City,
            e.ShippingAddress.Country, e.ShippingAddress.ZipCode);

        var order = Order.Create(e.BuyerId, address, e.Currency, checkoutId: e.Id);
        foreach (var item in e.Items)
            order.AddItem(item.ProductId, item.ProductName, Money.Of(item.UnitPrice, e.Currency), item.Quantity);

        db.Orders.Add(order);

        // 3) NEW 11.5) Start the saga: just a row, saved WITH the order
        db.Add(new OrderSaga { Id = order.Id.Value, StartedAt = DateTime.UtcNow });

        // 4) The command to Catalog + the alarm to ourselves
        messages.Add(new ReserveStockCommand(
            order.Id.Value,
            order.Items.Select(i => new StockItem(i.ProductId, i.Quantity)).ToList()));
        messages.Add(new ReserveStockTimeout(order.Id.Value));   // ⏰ rings in 2 minutes

        logger.LogInformation("📦 Order {OrderId} created, saga started", order.Id);
        return messages;
    }
}