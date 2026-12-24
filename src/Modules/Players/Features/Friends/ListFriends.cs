using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features.Friends;

/// <summary>GET /friends: by name (M-10).</summary>
internal static class ListFriends
{
    internal sealed record Query(Guid UserId, string? Search, string? Cursor, int PageSize) : IQuery<FriendPage>;

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options) : IQueryHandler<Query, FriendPage>
    {
        public async Task<Result<FriendPage>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            if (!await db.Players.AnyAsync(p => p.Id == query.UserId, cancellationToken))
            {
                return PlayersErrors.ProfileNotFound;
            }

            var ids = db.Friendships.FriendIdsOf(query.UserId);
            var friends = db.Players.AsNoTracking().Where(p => ids.Contains(p.Id));
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                if (NameSearch.Parse(query.Search) is not { } folded)
                {
                    return PlayersErrors.InvalidSearch;
                }

                friends = friends.Where(p => p.NameSearch.Contains(folded));
            }

            var page = friends;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var lastName, out var lastId))
                {
                    return PlayersErrors.InvalidCursor;
                }

                page = friends.Where(p => p.NameSearch.CompareTo(lastName) > 0
                    || (p.NameSearch == lastName && p.Id.CompareTo(lastId) > 0));
            }

            var total = await friends.CountAsync(cancellationToken);
            var rows = await page
                .OrderBy(p => p.NameSearch).ThenBy(p => p.Id)
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);
            var shown = rows.Take(query.PageSize).ToList();
            var next = rows.Count > query.PageSize ? Cursor.Encode(shown[^1].NameSearch, shown[^1].Id) : null;
            return new FriendPage(shown.Select(p => FriendItem.Of(p, options.Value.NewMatches)).ToList(), next, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(PlayerRoutes.Friends, async (
                    [Description("Part of the name, 2 to 40 characters")] string? search,
                    [Description("nextCursor of the page before")] string? cursor,
                    IUserContext user,
                    IQueryHandler<Query, FriendPage> handler,
                    CancellationToken cancellationToken,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, search, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForFriends()
                .Produces<FriendPage>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
