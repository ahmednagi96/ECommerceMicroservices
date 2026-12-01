using BuildingBlocks.Contracts.Catalog;
using Catalog.Domain.Catalog;
using Catalog.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;

namespace Catalog.API.Commands;

public sealed class ReleaseStockHandler(ILogger<ReleaseStockHandler> logger)
{
    [Transactional]
    public async Task Handle(ReleaseStockCommand command, CatalogDbContext db, CancellationToken ct)
    {
        // 1) What did we reserve for this order? (Items come with it: OwnsMany)
        var reservation = await db.StockReservations
            .FirstOrDefaultAsync(r => r.OrderId == command.OrderId, ct);

        if (reservation is null)
        {
            logger.LogInformation("Release for order {OrderId}: nothing was reserved", command.OrderId);
            return;
        }

        // 2) Already released, or was rejected? Nothing to give back (idempotency)
        if (reservation.Status != StockReservationStatus.Reserved)
        {
            logger.LogInformation("🔁 Release for order {OrderId} ignored: reservation is {Status}",
                command.OrderId, reservation.Status);
            return;
        }

        // 3) Give every item back, in ONE query for the products
        var productIds = reservation.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var item in reservation.Items)
        {
            if (products.TryGetValue(item.ProductId, out var product))
                product.Release(item.Quantity);
            else
                logger.LogWarning("Product {ProductId} no longer exists, skipped", item.ProductId);
        }

        // 4) Close the reservation so a second Release does nothing
        reservation.MarkReleased();

        logger.LogInformation("↩️ Stock released for order {OrderId}", command.OrderId);
        // Wolverine: SaveChangesAsync (stock + reservation) in ONE transaction
    }
}