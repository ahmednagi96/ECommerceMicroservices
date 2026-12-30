using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Pagination;

// Bind with [FromQuery]: ?page=1&pageSize=20
// [ApiController] returns 400 when a value is out of range
public sealed record PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // No upper limit: a page past the end is just an empty list
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = DefaultPageSize;
}
