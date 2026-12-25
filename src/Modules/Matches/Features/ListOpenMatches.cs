using System.ComponentModel;
using System.Globalization;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Common.Validation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Players.Contracts;
using SharedKernel;
using Position = Matches.Domain.Position;

namespace Matches.Features;

/// <summary>GET /matches: open matches with a free place, soonest first (M-20).</summary>
internal static class ListOpenMatches
{
    private const int ShownPlayers = 3;
    private const int MaxKm = 100;

    private static readonly string[] Formats = ["5x5", "6x6", "7x7", "8x8", "11x11"];

    internal sealed record Request
    {
        [FromQuery(Name = "date"), Description("A day in Baku, 2026-12-31")]
        public string? Date { get; init; }

        [FromQuery(Name = "myLevel"), Description("Only matches that fit the rating of the caller")]
        public bool? MyLevel { get; init; }

        [FromQuery(Name = "position"), Description("Matches that need this position or any")]
        public string? Position { get; init; }

        [FromQuery(Name = "format"), Description("5x5, 6x6, 7x7, 8x8 or 11x11")]
        public string? Format { get; init; }

        [FromQuery(Name = "latitude"), Description("Where the player is, together with longitude")]
        public double? Latitude { get; init; }

        [FromQuery(Name = "longitude")]
        public double? Longitude { get; init; }

        [FromQuery(Name = "maxKm"), Description("1 to 100, needs a location")]
        public int? MaxKm { get; init; }

        [FromQuery(Name = "cursor"), Description("nextCursor of the page before")]
        public string? Cursor { get; init; }

        [FromQuery(Name = "pageSize")]
        public int? PageSize { get; init; }
    }

    internal sealed record ShownPlayer(Guid Id, string Name);

    internal sealed record Item(
        Guid Id,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        FieldView Field,
        int? DistanceMeters,
        int Capacity,
        int TakenSeats,
        long PriceMinor,
        string Access,
        int? RatingMin,
        int? RatingMax,
        string? NeededPosition,
        IReadOnlyList<ShownPlayer> Players);

    internal sealed record Response(IReadOnlyList<Item> Items, string? NextCursor);

    internal sealed record Query(Guid UserId, Request Filter) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var filter = query.Filter;
            var pageSize = filter.PageSize ?? Paging.DefaultPageSize;
            if (Paging.Check(page: 1, pageSize) is { } invalidPage)
            {
                return invalidPage;
            }

            var now = clock.GetUtcNow();
            var matches = db.Matches.AsNoTracking().Where(m =>
                m.Status == MatchStatus.Active && m.Access != MatchAccess.Closed && m.StartsAt > now
                && db.Seats.Count(s => s.MatchId == m.Id && s.Status == SeatStatus.Taken) < m.Capacity
                && !db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == query.UserId && s.Status == SeatStatus.Taken));

            if (filter.Date is not null)
            {
                if (!DateOnly.TryParseExact(filter.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    || date.Year is < 2000 or > 9000)
                {
                    return Invalid("Date", "A date like 2026-12-31.");
                }

                var (from, to) = (BakuTime.DayStart(date), BakuTime.DayStart(date.AddDays(1)));
                matches = matches.Where(m => m.StartsAt >= from && m.StartsAt < to);
            }

            if (filter.Position is not null)
            {
                if (ExactEnum.Parse<Position>(filter.Position) is not { } position)
                {
                    return Invalid("Position", "Not a position.");
                }

                matches = matches.Where(m => m.NeededPosition == null || m.NeededPosition == position);
            }

            if (filter.Format is not null)
            {
                if (!Formats.Contains(filter.Format))
                {
                    return Invalid("Format", "Not a format.");
                }

                matches = matches.Where(m => m.Format == filter.Format);
            }

            if (filter.MyLevel == true && await players.FindAsync(query.UserId, cancellationToken) is { } me)
            {
                matches = me.IsNew
                    ? matches.Where(m => db.Seats.Count(s => s.MatchId == m.Id && s.Status == SeatStatus.Taken && s.WasNew
                        && (s.Source == SeatSource.Join || s.Source == SeatSource.Request)) < Lobby.MaxNewFromList)
                    : matches.Where(m => m.RatingMin == null || (m.RatingMin <= me.Rating && m.RatingMax >= me.Rating));
            }

            var place = ParseLocation(filter);
            if (place.IsFailure)
            {
                return place.Error;
            }

            var here = place.Value.Point;
            if (here is not null && filter.MaxKm is { } km)
            {
                var meters = km * 1000.0;
                matches = matches.Where(m => m.Location.IsWithinDistance(here, meters));
            }

            if (filter.Cursor is not null)
            {
                if (!Cursor.TryDecodeTime(filter.Cursor, out var lastAt, out var lastId))
                {
                    return MatchesErrors.InvalidCursor;
                }

                matches = matches.Where(m => m.StartsAt > lastAt || (m.StartsAt == lastAt && m.Id.CompareTo(lastId) > 0));
            }

            var rows = await matches.OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
                .Take(pageSize + 1)
                .Select(m => new { Match = m, Distance = here == null ? (double?)null : m.Location.Distance(here) })
                .ToListAsync(cancellationToken);
            var shown = rows.Take(pageSize).ToList();

            var ids = shown.Select(r => r.Match.Id).ToList();
            var seats = (await db.Seats.AsNoTracking()
                    .Where(s => ids.Contains(s.MatchId) && s.Status == SeatStatus.Taken)
                    .OrderBy(s => s.SeatNo)
                    .Select(s => new { s.MatchId, s.PlayerId })
                    .ToListAsync(cancellationToken))
                .ToLookup(s => s.MatchId, s => s.PlayerId);
            var names = await players.GetSummariesAsync(
                [.. ids.SelectMany(id => seats[id].Take(ShownPlayers)).Distinct()], cancellationToken);

            return new Response(
                [
                    .. shown.Select(r => new Item(
                        r.Match.Id,
                        r.Match.StartsAt,
                        r.Match.EndsAt,
                        FieldView.Of(r.Match),
                        r.Distance is { } d ? (int)Math.Round(d) : null,
                        r.Match.Capacity,
                        seats[r.Match.Id].Count(),
                        r.Match.PriceMinor,
                        r.Match.Access.ToString(),
                        r.Match.RatingMin,
                        r.Match.RatingMax,
                        r.Match.NeededPosition?.ToString(),
                        [.. seats[r.Match.Id].Take(ShownPlayers).Select(id => new ShownPlayer(id, names[id].Name))])),
                ],
                rows.Count > pageSize ? Cursor.Encode(shown[^1].Match.StartsAt, shown[^1].Match.Id) : null);
        }

        private static Result<(Point? Point, int? MaxKm)> ParseLocation(Request filter)
        {
            if (filter.Latitude is null && filter.Longitude is null)
            {
                return filter.MaxKm is null ? (null, null) : Invalid("MaxKm", "A distance needs latitude and longitude.");
            }

            // Written so that NaN fails too.
            return !(filter.Latitude is >= -90 and <= 90) ? Invalid("Latitude", "-90 to 90, together with longitude.")
                : !(filter.Longitude is >= -180 and <= 180) ? Invalid("Longitude", "-180 to 180, together with latitude.")
                : filter.MaxKm is < 1 or > MaxKm ? Invalid("MaxKm", $"1 to {MaxKm}.")
                : (new Point(filter.Longitude.Value, filter.Latitude.Value) { SRID = 4326 }, filter.MaxKm);
        }

        private static Error Invalid(string property, string message) => Error.Validation($"Validation.{property}", message);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(MatchRoutes.Matches, async (
                    [AsParameters] Request request, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, request), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForMatches()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
