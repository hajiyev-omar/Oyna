using System.ComponentModel;
using System.Globalization;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>GET /players/rating: M-35, highest first, equal ratings by id. "Yeni" players are not listed.</summary>
internal static class GetRatingList
{
    internal sealed record Item(int Place, Guid Id, string Name, string Position, string District, int Rating);

    internal sealed record Me(int? Place, string Name, int? Rating, bool IsNew, int? MonthChange);

    internal sealed record Response(IReadOnlyList<Item> Items, string? NextCursor, Me? Me);

    internal sealed record Query(Guid UserId, string? District, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var ranked = db.Players.AsNoTracking().Where(Player.Rated(options.Value.NewMatches));
            if (query.District is { } district)
            {
                if (!Districts.All.Contains(district))
                {
                    return PlayersErrors.InvalidDistrict;
                }

                ranked = ranked.Where(p => p.District == district);
            }

            var page = ranked;
            var before = 0;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var first, out var lastId)
                    || !int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lastRating))
                {
                    return PlayersErrors.InvalidCursor;
                }

                page = ranked.Where(p => p.Rating < lastRating || (p.Rating == lastRating && p.Id.CompareTo(lastId) > 0));
                before = await ranked.CountAsync(
                    p => p.Rating > lastRating || (p.Rating == lastRating && p.Id.CompareTo(lastId) <= 0), cancellationToken);
            }

            var rows = await page
                .OrderByDescending(p => p.Rating).ThenBy(p => p.Id)
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);
            var items = rows.Take(query.PageSize)
                .Select((p, i) => new Item(before + i + 1, p.Id, p.Name, p.Position.ToString(), p.District, p.Rating))
                .ToList();
            var next = rows.Count > query.PageSize ? Cursor.Encode(items[^1].Rating, items[^1].Id) : null;
            return new Response(items, next, await MeAsync(ranked, query, cancellationToken));
        }

        private async Task<Me?> MeAsync(IQueryable<Player> ranked, Query query, CancellationToken cancellationToken)
        {
            var me = await db.Players.AsNoTracking().SingleOrDefaultAsync(p => p.Id == query.UserId, cancellationToken);
            if (me is null)
            {
                return null;
            }

            if (me.IsNew(options.Value.NewMatches))
            {
                return new Me(Place: null, me.Name, Rating: null, IsNew: true, MonthChange: null);
            }

            int? place = query.District is null || query.District == me.District
                ? 1 + await ranked.CountAsync(
                    p => p.Rating > me.Rating || (p.Rating == me.Rating && p.Id.CompareTo(me.Id) < 0), cancellationToken)
                : null;
            var monthStart = BakuTime.MonthStart(clock.GetUtcNow());

            // Without the lines of a new player: the first visible rating minus them would be the hidden one.
            var change = await db.RatingChanges
                .Where(c => c.PlayerId == me.Id && c.At >= monthStart && !c.WasNew)
                .SumAsync(c => c.Delta, cancellationToken);
            return new Me(place, me.Name, me.Rating, IsNew: false, change);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{PlayerRoutes.Players}/rating", async (
                    [Description("A district of Baku, e.g. Yasamal")] string? district,
                    [Description("nextCursor of the page before")] string? cursor,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, district, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
