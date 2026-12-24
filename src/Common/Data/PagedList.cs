namespace Common.Data;

/// <summary>One page with offset paging: small admin tables only, feeds use keyset pagination.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}
