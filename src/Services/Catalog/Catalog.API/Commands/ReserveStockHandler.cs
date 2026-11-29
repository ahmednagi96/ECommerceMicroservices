using BuildingBlocks.Contracts.Catalog;
using Catalog.Domain.Catalog;
using Catalog.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.Attributes;

namespace Catalog.API.Commands;

public sealed class ReserveStockHandler(ILogger<ReserveStockHandler> logger)
{
    [Transactional]   // Wolverine: SaveChangesAsync + outbox in ONE transaction, after Handle
    public async Task<OutgoingMessages> Handle(
        ReserveStockCommand command, CatalogDbContext db, CancellationToken ct)
    {
        var replies = new OutgoingMessages();

        // 1) Same order again? Same answer, change nothing (idempotency)
        var existing = await db.StockReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.OrderId == command.OrderId, ct);

        if (existing is not null)
        {
            if (existing.Status == StockReservationStatus.Reserved)
                replies.Add(new StockReservedIntegrationEvent(command.OrderId));
            else
                replies.Add(new StockReservationFailedIntegrationEvent(
                    command.OrderId, existing.RejectionReason ?? $"Reservation is {existing.Status}."));

            logger.LogInformation(
                "🔁 Duplicate ReserveStock for order {OrderId}: replying {Status} again",
                command.OrderId, existing.Status);        
            return replies;
        }

        // 2) One quantity per product, then load all products in ONE query
        var requested = command.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var productIds = requested.Keys.ToList();

        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        // 3) Check EVERYTHING before touching anything (all or nothing)
        var problem = FindProblem(requested, products);
        if (problem is not null)
        {
            db.StockReservations.Add(StockReservation.Rejected(command.OrderId, problem));
            replies.Add(new StockReservationFailedIntegrationEvent(command.OrderId, problem));
            logger.LogWarning("❌ Order {OrderId} rejected: {Reason}", command.OrderId, problem);
            return replies;
        }

        // 4) All good: take the stock, and remember what we took (for ReleaseStock in 11.6)
        foreach (var (productId, quantity) in requested)
            products[productId].Reserve(quantity);

        db.StockReservations.Add(StockReservation.Reserved(
            command.OrderId, requested.Select(r => (r.Key, r.Value))));
        replies.Add(new StockReservedIntegrationEvent(command.OrderId));

        logger.LogInformation("✅ Stock reserved for order {OrderId}", command.OrderId);
        return replies;
    }

    private static string? FindProblem(
        Dictionary<Guid, int> requested, Dictionary<Guid, Product> products)
    {
        foreach (var (productId, quantity) in requested)
        {
            if (!products.TryGetValue(productId, out var product))
                return $"Product {productId} not found.";
            if (!product.HasStock(quantity))
                return $"Not enough stock for '{product.Name}'.";
        }
        return null;
    }
}