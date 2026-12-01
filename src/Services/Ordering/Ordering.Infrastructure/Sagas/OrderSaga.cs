using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Wolverine;
using Wolverine.Persistence.Sagas;

namespace Ordering.Infrastructure.Sagas;

// ⏰ The alarm: a message to ourselves, delivered after 2 minutes
public record ReserveStockTimeout(Guid OrderId) : TimeoutMessage(TimeSpan.FromMinutes(2));

public class OrderSaga : Saga
{
    public Guid Id { get; set; }            // = the OrderId (one saga per order)
    public DateTime StartedAt { get; set; }

    // ───────── The saga exists: one reply arrived ─────────

    // ✅ Catalog reserved the stock
    public async Task<ReleaseStockCommand?> Handle(
        [SagaIdentityFrom(nameof(StockReservedIntegrationEvent.OrderId))] StockReservedIntegrationEvent e,
        OrderingDbContext db, ILogger<OrderSaga> logger, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, e.OrderId, ct);
        MarkCompleted();

        if (order.Status == OrderStatus.Pending)
        {
            order.Confirm();
            logger.LogInformation("✅ Saga: order {OrderId} confirmed", e.OrderId);
            return null;   // nothing to send
        }

        // NEW 11.6) Customer cancelled while we were waiting → give the stock back
        logger.LogWarning("↩️ Saga: order {OrderId} is {Status}, releasing its stock", e.OrderId, order.Status);
        return new ReleaseStockCommand(e.OrderId);
    }

    // ❌ Catalog could not reserve
    public async Task Handle(
        [SagaIdentityFrom(nameof(StockReservationFailedIntegrationEvent.OrderId))] StockReservationFailedIntegrationEvent e,
        OrderingDbContext db, ILogger<OrderSaga> logger, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, e.OrderId, ct);
        order.Cancel();
        logger.LogInformation("❌ Saga: order {OrderId} cancelled: {Reason}", e.OrderId, e.Reason);

        MarkCompleted();
    }

    // ⏰ The alarm rang and no reply came
    public async Task Handle(
        [SagaIdentityFrom(nameof(ReserveStockTimeout.OrderId))] ReserveStockTimeout timeout,
        OrderingDbContext db, ILogger<OrderSaga> logger, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, timeout.OrderId, ct);
        order.Cancel();
        logger.LogWarning("⏰ Saga: no reply from Catalog, order {OrderId} cancelled", timeout.OrderId);

        MarkCompleted();
    }

    // ───────── The saga is gone: a message arrived too late ─────────

       // "Reserved" arrived and the saga is already gone
    public static async Task NotFound(
        [SagaIdentityFrom(nameof(StockReservedIntegrationEvent.OrderId))] StockReservedIntegrationEvent e,
        OrderingDbContext db, IMessageBus bus, ILogger<OrderSaga> logger, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == new OrderId(e.OrderId), ct);

        // Only a CANCELLED order holds stock it shouldn't (the trap: Confirmed = duplicate reply)
        if (order?.Status == OrderStatus.Cancelled)
        {
            await bus.SendAsync(new ReleaseStockCommand(e.OrderId));
            logger.LogWarning("↩️ Late StockReserved for cancelled order {OrderId}: releasing", e.OrderId);
            return;
        }

        logger.LogInformation("🔁 Late StockReserved for order {OrderId} ({Status}): ignored",
            e.OrderId, order?.Status);
    }

    public static void NotFound(
        [SagaIdentityFrom(nameof(StockReservationFailedIntegrationEvent.OrderId))] StockReservationFailedIntegrationEvent e,
        ILogger<OrderSaga> logger)
        => logger.LogInformation("Late StockReservationFailed for order {OrderId}: nothing was reserved, ignore", e.OrderId);

    public static void NotFound(
        [SagaIdentityFrom(nameof(ReserveStockTimeout.OrderId))] ReserveStockTimeout timeout,
        ILogger<OrderSaga> logger)
        => logger.LogDebug("Alarm for order {OrderId} after the saga finished: ignore", timeout.OrderId);

    private static Task<Order> LoadOrderAsync(OrderingDbContext db, Guid orderId, CancellationToken ct)
        => db.Orders.FirstAsync(o => o.Id == new OrderId(orderId), ct);
}