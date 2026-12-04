using System.ComponentModel.DataAnnotations;

namespace Basket.Infrastructure.ExternalServices.Catalog;

public sealed class CatalogClientOptions
{
    public const string SectionName = "CatalogClient";

    [Required, Url]
    public string GrpcAddress { get; init; } = string.Empty;

    [Range(1, 30)]
    public int DeadlineSeconds { get; init; } = 3;
}