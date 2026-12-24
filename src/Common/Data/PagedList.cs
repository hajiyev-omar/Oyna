using SharedKernel;

namespace Common.Data;

/// <summary>One page with offset paging: small admin tables only, feeds use keyset pagination.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class Paging
{
    public const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private const int MaxPage = 1_000_000;

    /// <summary>Null when the page can be read.</summary>
    public static Error? Check(int page, int pageSize) =>
        page is < 1 or > MaxPage
            ? Error.Validation("Validation.Page", $"The page is 1 to {MaxPage}.")
            : pageSize is < 1 or > MaxPageSize
                ? Error.Validation("Validation.PageSize", $"The page size is 1 to {MaxPageSize}.")
                : null;
}
