using System.Diagnostics;
using Catalog.Application.Caching;
using Catalog.Application.DTOs.Products.Responses;
using Catalog.Application.Queries;
using Catalog.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Catalog.Infrastructure.Queries;

public sealed class CatalogQueries(CatalogDbContext dbContext, HybridCache cache) : ICatalogQueries
{
       public async Task<ProductDetailsResponse?> GetProductByIdAsync(Guid id, CancellationToken ct)
    {
        var parent = Activity.Current;   // the request span, captured before HybridCache

        return await cache.GetOrCreateAsync(
            CatalogCacheKeys.Product(id),
            async token =>
            {
                // HybridCache runs this on another thread without our context
                Activity.Current ??= parent;

                return await dbContext.Products
                    .AsNoTracking()
                    .Where(p => p.Id == id)
                    .Select(p => new ProductDetailsResponse(
                        p.Id, p.Name, p.Description, p.Price, p.PriceVersion, p.ImageUrl))
                    .FirstOrDefaultAsync(token);
            },
            cancellationToken: ct);
    }

    public async Task<IReadOnlyList<ProductSummaryResponse>> GetProductsSummaryByIdAsync(Guid[] ids, CancellationToken ct)
    {
        return await dbContext.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new ProductSummaryResponse(p.Id, p.Name, p.ImageUrl, p.Price, p.Stock > 0))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ProductResponse>> GetPricesByIdsAsync(Guid[] ids, CancellationToken ct)
    {
        // No cache on purpose: prices must be fresh (used by Basket/Ordering)
        return await dbContext.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new ProductResponse(p.Id, p.Name, p.Price, p.PriceVersion))
            .ToListAsync(ct);
    }
}
