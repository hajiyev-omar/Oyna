using Access.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>
/// GET /owner/complexes/{complexId}/numbers: the four numbers of O-04 for today. They are compared with yesterday as it was booked at this
/// time yesterday; held slots and closed time are no bookings.
/// </summary>
internal static class GetNumbers
{
    internal sealed record Query(Caller Caller, Guid ComplexId) : IQuery<Response>;

    internal sealed record Response(
        DateOnly Date, Change Bookings, Change OccupancyPercent, long ExpectedIncomeMinor, NoShowPart NoShows, DateTimeOffset ServerTime);

    internal sealed record Change(int? Value, int? Before);

    internal sealed record NoShowPart(int Value, DateOnly Since);

    internal sealed class Handler(
        BookingsDbContext db,
        OwnerGate gate,
        IFieldsQueries fields,
        IMatchesQueries matches,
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
            var date = await fields.GetWorkingDayAsync(query.ComplexId, now, cancellationToken);
            var monday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
            var schedule = (await fields.GetScheduleAsync(
                query.ComplexId, monday < date ? monday : date.AddDays(-1), date, cancellationToken))!;

            var today = await CountAsync(schedule, date, now, cancellationToken);
            var yesterday = await CountAsync(schedule, date.AddDays(-1), now.AddDays(-1), cancellationToken);

            var week = await matches.FindRostersAsync(
                [.. schedule.Fields.Select(f => f.Id)], schedule.Days.Single(d => d.Date == monday).From, now, cancellationToken);
            var attendance = await access.GetAttendanceAsync([.. week.Select(m => m.MatchId)], cancellationToken);

            return new Response(
                date,
                new Change(today.Bookings, yesterday.Bookings),
                new Change(today.Occupancy, yesterday.Occupancy),
                today.IncomeMinor,
                new NoShowPart(attendance.Values.Sum(a => a.NoShows.Count), monday),
                now);
        }

        private sealed record DayNumbers(int Bookings, int? Occupancy, long IncomeMinor);

        /// <param name="madeBy">What was booked and closed until then.</param>
        private async Task<DayNumbers> CountAsync(
            ComplexSchedule schedule, DateOnly date, DateTimeOffset madeBy, CancellationToken cancellationToken)
        {
            var day = schedule.Days.Single(d => d.Date == date);
            Guid[] fieldIds = [.. schedule.Fields.Select(f => f.Id)];
            var time = new Span(day.From, day.To);
            var period = time.ToRange();
            var bookings = (await db.Bookings.AsNoTracking()
                    .Where(b => fieldIds.Contains(b.FieldId) && b.Period.Overlaps(period) && b.CreatedAt <= madeBy
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed))
                    .ToListAsync(cancellationToken))
                .Where(b => b.StartsAt >= day.From)
                .ToList();
            var closings = await db.Closings.ActiveIn(fieldIds, time).Where(c => c.CreatedAt <= madeBy).ToListAsync(cancellationToken);

            var booked = bookings.SelectMany(b => Span.Of(b.Period).Steps().Select(at => (b.FieldId, at))).ToHashSet();
            var forSale = day is { OpensAt: { } opensAt, ClosesAt: { } closesAt }
                ? schedule.Fields.SelectMany(f => new Span(opensAt, closesAt).Steps()
                    .Where(at => !f.NotForSale.Any(p => p.StartsAt <= at && at < p.EndsAt)
                        && !closings.Any(c => c.FieldId == f.Id && c.Time.From <= at && at < c.Time.To))
                    .Select(at => (f.Id, at)))
                : [];
            var all = booked.Union(forSale).Count();

            return new DayNumbers(
                bookings.Count,
                all == 0 ? null : (int)Math.Round(100.0 * booked.Count / all, MidpointRounding.AwayFromZero),
                bookings.Where(b => b.Kind != BookingKind.Championship).Sum(b => b.PriceMinor));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{OwnerRoutes.OneComplex}/numbers", async (
                    Guid complexId, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.ToCaller(), complexId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>();
    }
}
