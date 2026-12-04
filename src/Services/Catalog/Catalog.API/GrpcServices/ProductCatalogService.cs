using Catalog.Application.Queries;
using Catalog.Grpc;
using Catalog.Infrastructure.Data;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace Catalog.API.GrpcServices;

public sealed class ProductCatalogService(
    ICatalogQueries catalogQueries,
    CatalogDbContext dbContext) : ProductCatalog.ProductCatalogBase
{
    public override async Task<ProductReply> GetProduct(
        GetProductRequest request, ServerCallContext context)
    {
        var id = ParseId(request.ProductId);

        var product = await catalogQueries.GetProductByIdAsync(id, context.CancellationToken);

        if (product is null)
            throw new RpcException(new Status(StatusCode.NotFound, $"Product {id} was not found."));

        return new ProductReply
        {
            Id = product.Id.ToString(),
            Name = product.Name,
            Price = product.Price,
            // PriceVersion = product.PriceVersion
        };
    }

    public override async Task<GetPricesReply> GetPrices(
        GetPricesRequest request, ServerCallContext context)
    {
        if (request.ProductIds.Count is 0 or > 100)
            throw new RpcException(new Status(StatusCode.InvalidArgument,
                "product_ids must contain between 1 and 100 items."));

        var ids = request.ProductIds.Select(ParseId).ToArray();

        var products = await dbContext.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Price, p.PriceVersion })
            .ToListAsync(context.CancellationToken);

        var reply = new GetPricesReply();
        reply.Products.AddRange(products.Select(p => new ProductReply
        {
            Id = p.Id.ToString(),
            Name = p.Name,
            Price = p.Price,
            PriceVersion = p.PriceVersion,
        }));

        return reply;
    }

    private static Guid ParseId(string value) =>
        Guid.TryParse(value, out var id)
            ? id
            : throw new RpcException(new Status(StatusCode.InvalidArgument,
                $"'{value}' is not a valid product id."));
}