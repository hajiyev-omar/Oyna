using Access.Contracts;
using Bookings.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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

            var time = await UsedTime.ReadAsync(db, schedule, cancellationToken);
            var (today, yesterday) = (time.On(date, now), time.On(date.AddDays(-1), now.AddDays(-1)));

            var week = await matches.FindRostersAsync(
                [.. schedule.Fields.Select(f => f.Id)], schedule.Days.Single(d => d.Date == monday).From, now, cancellationToken);
            var attendance = await access.GetAttendanceAsync([.. week.Select(m => m.MatchId)], cancellationToken);

            return new Response(
                date,
                new Change(today.Bookings.Count, yesterday.Bookings.Count),
                new Change(OccupancyOf(today), OccupancyOf(yesterday)),
                today.IncomeMinor,
                new NoShowPart(attendance.Values.Sum(a => a.NoShows.Count), monday),
                now);
        }

        private static int? OccupancyOf(UsedDay day) => UsedDay.Percent(day.Booked.Count, day.All.Count());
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
