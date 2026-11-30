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
    public async Task Handle(
        [SagaIdentityFrom(nameof(StockReservedIntegrationEvent.OrderId))] StockReservedIntegrationEvent e,
        OrderingDbContext db, ILogger<OrderSaga> logger, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, e.OrderId, ct);

        if (order.Status == OrderStatus.Pending)
        {
            order.Confirm();
            logger.LogInformation("✅ Saga: order {OrderId} confirmed", e.OrderId);
        }
        else
        {
            // Customer cancelled while we were waiting → stock must go back (11.6)
            logger.LogWarning("⚠️ Saga: order {OrderId} is {Status} but stock was reserved", e.OrderId, order.Status);
        }

        MarkCompleted();   // delete the saga row: we're done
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

    public static void NotFound(
        [SagaIdentityFrom(nameof(StockReservedIntegrationEvent.OrderId))] StockReservedIntegrationEvent e,
        ILogger<OrderSaga> logger)
        => logger.LogWarning("⚠️ Late StockReserved for order {OrderId}: stock must be released (11.6)", e.OrderId);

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