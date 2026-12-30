using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Pagination;

// Bind with [FromQuery]: ?pageNumber=1&pageSize=20
// [ApiController] returns 400 when a value is out of range
public sealed record PageRequest
{
    public const int MaxPageNumber = 100;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [Range(1, MaxPageNumber)]
    public int PageNumber { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = DefaultPageSize;
}
