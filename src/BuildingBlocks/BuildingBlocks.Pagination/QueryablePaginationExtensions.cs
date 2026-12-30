namespace BuildingBlocks.Pagination;

public static class QueryablePaginationExtensions
{
    // IOrderedQueryable on purpose: paging without an order gives random pages
    public static IQueryable<T> Paginate<T>(this IOrderedQueryable<T> query, PageRequest page) =>
        query
            .Skip((page.PageNumber - 1) * page.PageSize)
            .Take(page.PageSize);
}
