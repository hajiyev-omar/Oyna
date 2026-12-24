using System.ComponentModel;
using System.Globalization;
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

/// <summary>GET /friends/requests: waiting for the caller's answer, newest first (M-10).</summary>
internal static class ListFriendRequests
{
    internal sealed record Query(Guid UserId, string? Cursor, int PageSize) : IQuery<FriendPage>;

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

            var requests = db.Friendships.AsNoTracking().RequestsTo(query.UserId);
            var page = requests;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var first, out var lastId)
                    || !DateTimeOffset.TryParseExact(first, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    return PlayersErrors.InvalidCursor;
                }

                var lastAt = parsed.ToUniversalTime();
                page = requests.Where(f => f.RequestedAt < lastAt
                    || (f.RequestedAt == lastAt && f.RequestedBy.CompareTo(lastId) > 0));
            }

            var total = await requests.CountAsync(cancellationToken);
            var rows = await page
                .OrderByDescending(f => f.RequestedAt).ThenBy(f => f.RequestedBy)
                .Take(query.PageSize + 1)
                .Join(db.Players, f => f.RequestedBy, p => p.Id, (f, p) => new { f.RequestedAt, Player = p })
                .OrderByDescending(r => r.RequestedAt).ThenBy(r => r.Player.Id)
                .ToListAsync(cancellationToken);
            var shown = rows.Take(query.PageSize).ToList();
            var next = rows.Count > query.PageSize
                ? Cursor.Encode(shown[^1].RequestedAt.ToString("O", CultureInfo.InvariantCulture), shown[^1].Player.Id)
                : null;
            return new FriendPage(shown.Select(r => FriendItem.Of(r.Player, options.Value.NewMatches)).ToList(), next, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{PlayerRoutes.Friends}/requests", async (
                    [Description("nextCursor of the page before")] string? cursor,
                    IUserContext user,
                    IQueryHandler<Query, FriendPage> handler,
                    CancellationToken cancellationToken,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForFriends()
                .Produces<FriendPage>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
