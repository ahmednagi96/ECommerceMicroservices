namespace BuildingBlocks.Pagination;

public static class QueryablePaginationExtensions
{
    // IOrderedQueryable on purpose: paging without an order gives random pages
    public static IQueryable<T> Paginate<T>(this IOrderedQueryable<T> query, PageRequest paging)
    {
        // long math: a huge page number must not overflow into a negative offset
        var offset = (paging.Page - 1L) * paging.PageSize;

        return query
            .Skip((int)Math.Min(offset, int.MaxValue))
            .Take(paging.PageSize);
    }
}
