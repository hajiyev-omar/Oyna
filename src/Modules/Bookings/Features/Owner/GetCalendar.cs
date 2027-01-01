using System.ComponentModel;
using System.Globalization;
using Access.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Championships.Contracts;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>GET /owner/complexes/{complexId}/calendar (O-04): a working day or a week with everything that is not free.</summary>
internal static class GetCalendar
{
    private const int MaxDaysBack = 366;
    private const int MaxDaysAhead = 180;

    internal sealed record Query(Caller Caller, Guid ComplexId, string? Date, string? View) : IQuery<Response>;

    internal sealed record Response(
        Guid ComplexId, string TimeZone, DateOnly From, DateOnly To, IReadOnlyList<FieldColumn> Fields, DateTimeOffset ServerTime);

    internal sealed record FieldColumn(Guid Id, string Name, string Format, IReadOnlyList<Day> Days, bool IsActive);

    internal sealed record Day(
        DateOnly Date, DateTimeOffset? OpensAt, DateTimeOffset? ClosesAt, IReadOnlyList<Period> NotForSale, IReadOnlyList<Entry> Entries);

    internal sealed record Period(DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal sealed record Entry(
        [property: Description("Held, Gathering, Confirmed, Own, Closed or Game")] string State,
        Guid? BookingId,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        long? PriceMinor,
        DateTimeOffset? HoldExpiresAt,
        MatchPart? Match,
        OwnPart? Own,
        ClosingPart? Closing,
        GameDto? Game);

    internal sealed record MatchPart(string CaptainName, int TakenSeats, int Capacity, DateTimeOffset GatheringDeadline, int Entered);

    internal sealed record OwnPart(string CustomerName, bool IsRepeated);

    internal sealed record ClosingPart(Guid Id, [property: Description("Repair, OwnUse or Other")] string Reason, string? Comment);

    internal sealed class Handler(
        BookingsDbContext db,
        OwnerGate gate,
        OccupiedTime occupied,
        IFieldsQueries fields,
        IPlayersQueries players,
        IAccessQueries access,
        TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var place = await gate.ComplexAsync(query.Caller, query.ComplexId, Right.Everyday, cancellationToken);
            if (place.IsFailure)
            {
                return place.Error;
            }

            var now = clock.GetUtcNow();
            var today = await fields.GetWorkingDayAsync(query.ComplexId, now, cancellationToken);
            if (ParseDays(query, today) is not { } days)
            {
                return Error.Validation("Validation.Date", $"A day from {MaxDaysBack} days ago to {MaxDaysAhead} days ahead, 2026-12-31.");
            }

            if (query.View is not (null or "Day" or "Week"))
            {
                return Error.Validation("Validation.View", "The view is Day or Week.");
            }

            var schedule = (await fields.GetScheduleAsync(query.ComplexId, days.From, days.To, cancellationToken))!;
            var time = new Span(schedule.Days[0].From, schedule.Days[^1].To);
            Guid[] fieldIds = [.. schedule.Fields.Select(f => f.Id)];
            var live = (await occupied.ReadAsync(fieldIds, time, now, cancellationToken)).ToLookup(b => b.Booking.FieldId);
            var closings = (await db.Closings.ActiveIn(fieldIds, time).ToListAsync(cancellationToken)).ToLookup(c => c.FieldId);
            var details = await DetailsAsync([.. live.SelectMany(b => b)], cancellationToken);

            return new Response(
                query.ComplexId, schedule.TimeZone, days.From, days.To,
                [
                    .. schedule.Fields.Select(f => new FieldColumn(f.Id, f.Name, f.Format,
                    [
                        .. schedule.Days.Select(day => new Day(
                            day.Date, day.OpensAt, day.ClosesAt,
                            [.. f.NotForSale.Where(p => p.Day == day.Date).Select(p => new Period(p.StartsAt, p.EndsAt))],
                            EntriesOf(day, [.. live[f.Id]], closings[f.Id], details, now))),
                    ], f.IsActive)),
                ],
                now);
        }

        private static (DateOnly From, DateOnly To)? ParseDays(Query query, DateOnly today)
        {
            var date = today;
            if (query.Date is not null
                && !DateOnly.TryParseExact(query.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return null;
            }

            if (date < today.AddDays(-MaxDaysBack) || date > today.AddDays(MaxDaysAhead))
            {
                return null;
            }

            var monday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
            return query.View == "Week" ? (monday, monday.AddDays(6)) : (date, date);
        }

        private sealed record Details(
            IReadOnlyDictionary<Guid, PlayerSummary> Captains,
            IReadOnlyDictionary<Guid, MatchAttendance> Attendance,
            IReadOnlyDictionary<Guid, (OwnBooking Own, bool IsRepeated)> Own,
            IReadOnlyDictionary<Guid, GameCard> Games);

        private async Task<Details> DetailsAsync(IReadOnlyList<LiveBooking> live, CancellationToken cancellationToken)
        {
            var matches = live.Select(b => b.Match).OfType<BookedMatch>().ToList();
            var ownIds = live.Where(b => b.Booking.Kind == BookingKind.Own).Select(b => b.Booking.Id).ToList();
            var own = await db.OwnBookings.AsNoTracking()
                .Where(o => ownIds.Contains(o.BookingId))
                .Select(o => new { Own = o, IsRepeated = db.OwnBookings.Any(x => x.SeriesId == o.SeriesId && x.BookingId != o.BookingId) })
                .ToListAsync(cancellationToken);
            return new Details(
                await players.GetSummariesAsync([.. matches.Select(m => m.CaptainId).Distinct()], cancellationToken),
                await access.GetAttendanceAsync([.. matches.Select(m => m.MatchId)], cancellationToken),
                own.ToDictionary(o => o.Own.BookingId, o => (o.Own, o.IsRepeated)),
                await occupied.GamesAsync(live.Select(b => b.Booking), cancellationToken));
        }

        private static List<Entry> EntriesOf(
            ScheduleDay day, IReadOnlyList<LiveBooking> live, IEnumerable<Closing> closings, Details details, DateTimeOffset now)
        {
            var entries = live.Where(b => b.Time.From >= day.From && b.Time.From < day.To).Select(b => EntryOf(b, details, now)).ToList();
            if (day is { OpensAt: { } opensAt, ClosesAt: { } closesAt })
            {
                // A closing can last for days. It is shown in the open hours, between the bookings that stayed in it.
                entries.AddRange(
                    from closing in closings
                    let open = closing.Time.Common(new Span(opensAt, closesAt))
                    where open is not null
                    from piece in open.Value.Without(live.Select(b => b.Time))
                    select new Entry(
                        "Closed", null, piece.From, piece.To, null, null, null, null,
                        new ClosingPart(closing.Id, closing.Reason.ToString(), closing.Comment), null));
            }

            return [.. entries.OrderBy(e => e.StartsAt)];
        }

        private static Entry EntryOf(LiveBooking live, Details details, DateTimeOffset now)
        {
            var (booking, match) = live;
            var own = details.Own.GetValueOrDefault(booking.Id);
            return new Entry(
                StateOf(live, now),
                booking.Id,
                booking.StartsAt,
                booking.EndsAt,
                booking.PriceMinor,
                live.IsHold ? booking.HoldExpiresAt : null,
                match is null ? null : new MatchPart(
                    details.Captains.GetValueOrDefault(match.CaptainId)?.Name ?? string.Empty,
                    match.Players.Count,
                    match.Capacity,
                    match.GatherDeadline,
                    details.Attendance[match.MatchId].Entries.Count),
                own.Own is null ? null : new OwnPart(own.Own.CustomerName, own.IsRepeated),
                Closing: null,
                GameDto.Of(details.Games.GetValueOrDefault(booking.Id)));
        }

        private static string StateOf(LiveBooking live, DateTimeOffset now) => live switch
        {
            { Booking.Kind: BookingKind.Own } => "Own",
            { Booking.Kind: BookingKind.Championship } => "Game",
            { IsHold: true } => "Held",
            { Match: { } match } when match.Players.Count < match.Capacity && now < match.GatherDeadline => "Gathering",
            _ => "Confirmed",
        };
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{OwnerRoutes.OneComplex}/calendar", async (
                    Guid complexId,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [FromQuery(Name = "date"), Description("Working day, 2026-12-31; today by default")] string? date = null,
                    [FromQuery(Name = "view"), Description("Day or Week, from Monday to Sunday")] string? view = null) =>
                {
                    var result = await handler.Handle(new Query(user.ToCaller(), complexId, date, view), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
