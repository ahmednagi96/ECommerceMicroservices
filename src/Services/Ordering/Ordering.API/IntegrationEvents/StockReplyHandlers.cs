using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Wolverine.Attributes;

namespace Ordering.API.IntegrationEvents;

// ✅ Catalog reserved the stock → confirm the order
public sealed class StockReservedHandler(ILogger<StockReservedHandler> logger)
{
    [Transactional]
    public async Task Handle(StockReservedIntegrationEvent e, OrderingDbContext db, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == new OrderId(e.OrderId), ct);
        if (order is null)
        {
            logger.LogWarning("StockReserved for unknown order {OrderId}", e.OrderId);
            return;
        }

        // Only a Pending order can be confirmed (duplicate reply, or cancelled meanwhile)
        if (order.Status != OrderStatus.Pending)
        {
            logger.LogWarning("Order {OrderId} is {Status}, StockReserved ignored", e.OrderId, order.Status);
            return;
        }

        order.Confirm();   // raises OrderConfirmedDomainEvent 📢
        logger.LogInformation("✅ Order {OrderId} confirmed automatically", e.OrderId);
    }
}

// ❌ Catalog could not reserve → cancel the order
public sealed class StockReservationFailedHandler(ILogger<StockReservationFailedHandler> logger)
{
    [Transactional]
    public async Task Handle(StockReservationFailedIntegrationEvent e, OrderingDbContext db, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == new OrderId(e.OrderId), ct);
        if (order is null)
        {
            logger.LogWarning("StockReservationFailed for unknown order {OrderId}", e.OrderId);
            return;
        }

        order.Cancel();   // already safe to call twice (returns if Cancelled)
        logger.LogInformation("❌ Order {OrderId} cancelled: {Reason}", e.OrderId, e.Reason);
    }
}