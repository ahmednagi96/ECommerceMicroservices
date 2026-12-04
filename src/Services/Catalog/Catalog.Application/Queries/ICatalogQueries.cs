using Catalog.Application.DTOs.Products.Responses;

namespace Catalog.Application.Queries;

public interface ICatalogQueries
{
    // Returns null when the product does not exist
    Task<ProductDetailsResponse?> GetProductByIdAsync(Guid id, CancellationToken ct);

    // Returns only the products that exist (missing ids are skipped)
    Task<IReadOnlyList<ProductSummaryResponse>> GetProductsSummaryByIdAsync(Guid[] ids, CancellationToken ct);

    // Current price + version for each id (missing ids are skipped)
    Task<IReadOnlyList<ProductResponse>> GetPricesByIdsAsync(Guid[] ids, CancellationToken ct);

}
