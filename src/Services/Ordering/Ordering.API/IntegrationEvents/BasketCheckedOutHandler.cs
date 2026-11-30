using BuildingBlocks.Contracts.Basket;
using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Wolverine.Attributes;

namespace Ordering.API.IntegrationEvents;

public sealed class BasketCheckedOutHandler(ILogger<BasketCheckedOutHandler> logger)
{
    [Transactional]   // Wolverine saves the order + the outbox row in ONE transaction
    public async Task<ReserveStockCommand?> Handle(
        BasketCheckedOutIntegrationEvent e, OrderingDbContext db, CancellationToken ct)
    {
        // 1) Same checkout again? Nothing to create, nothing to send
        if (await db.Orders.AnyAsync(o => o.CheckoutId == e.Id, ct))
        {
            logger.LogWarning("🔁 Duplicate checkout {CheckoutId} ignored", e.Id);
            return null;
        }

        // 2) Contract → our domain (same as before)
        var address = Address.Create(
            e.ShippingAddress.Street, e.ShippingAddress.City,
            e.ShippingAddress.Country, e.ShippingAddress.ZipCode);

        var order = Order.Create(e.BuyerId, address, e.Currency, checkoutId: e.Id);

        foreach (var item in e.Items)
            order.AddItem(item.ProductId, item.ProductName, Money.Of(item.UnitPrice, e.Currency), item.Quantity);

        db.Orders.Add(order);

        logger.LogInformation("📦 Order {OrderId} created from checkout {CheckoutId}, asking Catalog to reserve",
            order.Id, e.Id);

        // 3) The command to Catalog (sent AFTER the commit, thanks to the outbox)
        return new ReserveStockCommand(
            order.Id.Value,
            order.Items.Select(i => new StockItem(i.ProductId, i.Quantity)).ToList());
    }
}