# Query template

Real examples: `Teams/Features/GetTeam.cs` (one), `Matches/Features/ListPastMatches.cs` (a feed),
`Matches/Features/Disputes/Admin/ListDisputes.cs` (an admin table). There is no cache in the project.

```csharp
namespace Matches.Features;

/// <summary>GET /matches/mine/past, newest first.</summary>
internal static class ListPastMatches
{
    internal sealed record Item(Guid Id, DateTimeOffset StartsAt, string ComplexName);

    internal sealed record Response(IReadOnlyList<Item> Items, string? NextCursor);

    internal sealed record Query(Guid UserId, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var matches = db.Matches.AsNoTracking()
                .Where(m => db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == query.UserId));
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecodeTime(query.Cursor, out var lastAt, out var lastId))
                {
                    return MatchesErrors.InvalidCursor;
                }

                matches = matches.Where(m => m.StartsAt < lastAt || (m.StartsAt == lastAt && m.Id.CompareTo(lastId) < 0));
            }

            var rows = await matches
                .OrderByDescending(m => m.StartsAt).ThenByDescending(m => m.Id)
                .Take(query.PageSize + 1)
                .Select(m => new Item(m.Id, m.StartsAt, m.ComplexName))
                .ToListAsync(cancellationToken);
            var shown = rows.Take(query.PageSize).ToList();
            return new Response(shown, rows.Count > query.PageSize ? Cursor.Encode(shown[^1].StartsAt, shown[^1].Id) : null);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("matches/mine/past", async (
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    string? cursor = null,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Matches")
                .RequireAuthorization(Policies.Player)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
```

## Rules

- `AsNoTracking()` + `.Select(...)` to a response record. Never return entities.
- Feeds: keyset pagination with a unique last key. Small admin tables: `PagedList<T>` and `Paging.Check`.
- Names and ratings of players come from `IPlayersQueries`, for the whole page in one call. No calls inside a loop.
- Queries have no validators: bad input returns a `Validation.*` error from the handler.
- A new player's rating is `null` for everyone, also in a change or a sum it can be counted back from.
