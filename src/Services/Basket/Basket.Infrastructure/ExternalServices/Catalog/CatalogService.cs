using Basket.Domain.Contracts;
using Catalog.Grpc;
using Grpc.Core;

namespace Basket.Infrastructure.ExternalServices.Catalog;

public sealed class CatalogService(ProductCatalog.ProductCatalogClient client) : ICatalogService
{
    public async Task<CatalogProductDto?> GetProductByIdAsync(
        Guid productId, CancellationToken cancellationToken = default)
    {
        try
        {
            var reply = await client.GetProductAsync(
                new GetProductRequest { ProductId = productId.ToString() },
                cancellationToken: cancellationToken);

            return ToDto(reply);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<CatalogProductDto>> GetPricesAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
    {
        var request = new GetPricesRequest();
        request.ProductIds.AddRange(productIds.Select(id => id.ToString()));

        var reply = await client.GetPricesAsync(request, cancellationToken: cancellationToken);

        return reply.Products.Select(ToDto).ToList();
    }

    private static CatalogProductDto ToDto(ProductReply p) =>
        new(Guid.Parse(p.Id), p.Name, p.Price, p.PriceVersion);
}