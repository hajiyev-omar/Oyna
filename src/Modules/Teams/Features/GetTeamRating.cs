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
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>GET /teams/rating: the tab "Komandalar" of M-35, highest first, equal ratings by id. New teams are not listed.</summary>
internal static class GetTeamRating
{
    internal sealed record Item(
        int Place, Guid Id, string Name, string District, string Format, DateTimeOffset? LogoUpdatedAt, int MemberCount, int Rating);

    internal sealed record Mine(int Place, Guid Id, string Name, DateTimeOffset? LogoUpdatedAt, int Rating, int MonthChange);

    internal sealed record Response(IReadOnlyList<Item> Items, string? NextCursor, Mine? Mine);

    internal sealed record Query(Guid UserId, string? District, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(TeamsDbContext db, IOptions<TeamsOptions> options, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var ranked = db.Teams.AsNoTracking().Where(Team.Rated(options.Value.NewMatches));
            if (query.District is { } district)
            {
                if (!Districts.All.Contains(district))
                {
                    return TeamsErrors.InvalidDistrict;
                }

                ranked = ranked.Where(t => t.District == district);
            }

            var page = ranked;
            var before = 0;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var first, out var lastId)
                    || !int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lastRating))
                {
                    return TeamsErrors.InvalidCursor;
                }

                page = ranked.Where(t => t.Rating < lastRating || (t.Rating == lastRating && t.Id.CompareTo(lastId) > 0));
                before = await ranked.CountAsync(
                    t => t.Rating > lastRating || (t.Rating == lastRating && t.Id.CompareTo(lastId) <= 0), cancellationToken);
            }

            var rows = await page
                .OrderByDescending(t => t.Rating).ThenBy(t => t.Id)
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);
            var shown = rows.Take(query.PageSize).ToList();
            var counts = await db.MemberCountsAsync([.. shown.Select(t => t.Id)], cancellationToken);
            var items = shown
                .Select((t, i) => new Item(
                    before + i + 1, t.Id, t.Name, t.District, t.Format, t.LogoUpdatedAt, counts[t.Id], t.Rating))
                .ToList();
            var next = rows.Count > query.PageSize ? Cursor.Encode(items[^1].Rating, items[^1].Id) : null;
            return new Response(items, next, await MineAsync(ranked, query.UserId, cancellationToken));
        }

        private async Task<Mine?> MineAsync(IQueryable<Team> ranked, Guid userId, CancellationToken cancellationToken)
        {
            var best = await ranked
                .Where(t => db.Members.Any(m => m.TeamId == t.Id && m.PlayerId == userId))
                .OrderByDescending(t => t.Rating).ThenBy(t => t.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (best is null)
            {
                return null;
            }

            var monthStart = BakuTime.MonthStart(clock.GetUtcNow());
            var change = await db.RatingChanges
                .Where(c => c.TeamId == best.Id && c.At >= monthStart)
                .SumAsync(c => c.Delta, cancellationToken);
            var place = await ranked.PlaceOfAsync(best, options.Value.NewMatches, cancellationToken);
            return new Mine(place, best.Id, best.Name, best.LogoUpdatedAt, best.Rating, change);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{TeamRoutes.Teams}/rating", async (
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
                .ForTeams()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
