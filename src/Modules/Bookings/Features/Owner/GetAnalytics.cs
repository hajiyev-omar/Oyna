using System.ComponentModel;
using Access.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>
/// GET /owner/analytics: the numbers of O-14, for one complex of the owner or all of them. They are compared with the same number of days
/// before as it was booked by this time then, like <see cref="GetNumbers"/>.
/// </summary>
internal static class GetAnalytics
{
    private const int HoursOfColumn = 2;

    /// <summary>A match says who did not come this long after its end (<c>Access:NoShowDelay</c>). Earlier it would count only those who came.</summary>
    private static readonly TimeSpan NoShowsAreKnownAfter = TimeSpan.FromHours(6);

    private static readonly int[] Periods = [7, 30, 90];

    internal sealed record Query(Guid OwnerId, int Days, Guid? ComplexId) : IQuery<Response>;

    internal sealed record Response(
        DateOnly From,
        DateOnly To,
        [property: Description("Occupancy of earlier days uses the oldest known hours and prices")] DateOnly? ExactSince,
        PercentPart OccupancyPercent,
        MoneyPart ExpectedIncomeMinor,
        NoShowPart NoShows,
        HeatMapPart HeatMap,
        IReadOnlyList<WeekPart> Weeks,
        DateTimeOffset ServerTime);

    internal sealed record PercentPart(int? Value, int? Before);

    internal sealed record MoneyPart(long Value, long Before);

    internal sealed record NoShowPart(double? Percent, double? PercentBefore, int Count, int Players);

    internal sealed record HeatMapPart(IReadOnlyList<ColumnPart> Columns, IReadOnlyList<RowPart> Rows);

    internal sealed record ColumnPart(string From, string To);

    internal sealed record RowPart(string Day, IReadOnlyList<int?> Percents);

    internal sealed record WeekPart(DateOnly From, DateOnly To, long IncomeMinor, bool IsCurrent);

    /// <summary>The same days at all complexes.</summary>
    private sealed record Period(DateOnly From, DateOnly To, DateTimeOffset Now)
    {
        public IEnumerable<DateOnly> Days => DaysBetween(From, To);

        public Period Before(int days) => new(From.AddDays(-days), To.AddDays(-days), Now.AddDays(-days));
    }

    private sealed record Place(ComplexSchedule Schedule, UsedTime Time);

    internal sealed class Handler(
        BookingsDbContext db, IFieldsQueries fields, IMatchesQueries matches, IAccessQueries access, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (!Periods.Contains(query.Days))
            {
                return Error.Validation("Validation.Days", $"The period is one of: {string.Join(", ", Periods)} days.");
            }

            var complexes = (await fields.GetComplexesOfOwnerAsync(query.OwnerId, cancellationToken))
                .Where(c => query.ComplexId is null || c.Id == query.ComplexId).ToList();
            if (complexes.Count == 0 && query.ComplexId is not null)
            {
                return BookingErrors.ComplexNotFound;
            }

            var now = clock.GetUtcNow();
            var today = await TodayAsync(complexes, now, cancellationToken);
            var period = new Period(today.AddDays(1 - query.Days), today, now);
            var before = period.Before(query.Days);
            var (firstWeek, lastWeek) = (MondayOf(period.From), MondayOf(today));

            var places = new List<Place>();
            foreach (var complex in complexes)
            {
                var first = before.From < firstWeek ? before.From : firstWeek;
                var schedule = (await fields.GetScheduleAsync(complex.Id, first, lastWeek.AddDays(6), cancellationToken))!;
                places.Add(new Place(schedule, await UsedTime.ReadAsync(db, schedule, cancellationToken)));
            }

            var (used, usedBefore) = (DaysOf(places, period), DaysOf(places, before));
            return new Response(
                period.From,
                period.To,
                places.Count == 0 ? null : places.Max(p => p.Schedule.ExactSince),
                new PercentPart(OccupancyOf(used), OccupancyOf(usedBefore)),
                new MoneyPart(used.Sum(d => d.Used.IncomeMinor), usedBefore.Sum(d => d.Used.IncomeMinor)),
                await CountNoShowsAsync(places, period, before, cancellationToken),
                HeatMapOf(used),
                [
                    .. DaysBetween(firstWeek, lastWeek).Where(d => d.DayOfWeek == DayOfWeek.Monday).Select(monday => new WeekPart(
                        monday,
                        monday.AddDays(6),
                        places.Sum(p => DaysBetween(monday, monday.AddDays(6)).Sum(d => p.Time.On(d, now).IncomeMinor)),
                        monday == lastWeek)),
                ],
                now);
        }

        /// <summary>One for all complexes: while one is still working after midnight, its evening is today.</summary>
        private async Task<DateOnly> TodayAsync(List<ComplexCard> complexes, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var today = BakuTime.DateOf(now);
            foreach (var complex in complexes)
            {
                var day = await fields.GetWorkingDayAsync(complex.Id, now, cancellationToken);
                today = day < today ? day : today;
            }

            return today;
        }

        private async Task<NoShowPart> CountNoShowsAsync(
            List<Place> places, Period period, Period before, CancellationToken cancellationToken)
        {
            var (value, earlier) = (new List<Guid>(), new List<Guid>());
            foreach (var schedule in places.Select(p => p.Schedule))
            {
                var start = StartOf(period);
                var rosters = await matches.FindRostersAsync(
                    [.. schedule.Fields.Select(f => f.Id)], StartOf(before), period.Now, cancellationToken);
                value.AddRange(rosters.Where(m => m.StartsAt >= start && IsKnown(m, period)).Select(m => m.MatchId));
                earlier.AddRange(rosters.Where(m => m.StartsAt < start && IsKnown(m, before)).Select(m => m.MatchId));

                DateTimeOffset StartOf(Period p) => schedule.Days.Single(d => d.Date == p.From).From;
            }

            var attendance = await access.GetAttendanceAsync([.. value, .. earlier], cancellationToken);
            var (now, then) = (Count(value), Count(earlier));
            return new NoShowPart(PercentOf(now), PercentOf(then), now.Missing, now.All);

            (int Missing, int All) Count(List<Guid> ids) =>
                (ids.Sum(id => attendance[id].NoShows.Count), ids.Sum(id => attendance[id].NoShows.Count + attendance[id].Entries.Count));

            static bool IsKnown(MatchRoster match, Period p) => match.EndsAt + NoShowsAreKnownAfter <= p.Now;

            static double? PercentOf((int Missing, int All) count) =>
                count.All == 0 ? null : Math.Round(100.0 * count.Missing / count.All, 1, MidpointRounding.AwayFromZero);
        }
    }

    private static List<(TimeZoneInfo Zone, UsedDay Used)> DaysOf(List<Place> places, Period period) =>
    [
        .. places.SelectMany(p =>
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(p.Schedule.TimeZone);
            return period.Days.Select(d => (zone, p.Time.On(d, period.Now)));
        }),
    ];

    private static int? OccupancyOf(List<(TimeZoneInfo Zone, UsedDay Used)> days) =>
        UsedDay.Percent(days.Sum(d => d.Used.Booked.Count), days.Sum(d => d.Used.All.Count()));

    /// <summary>Two hours are a column. The night after midnight is right of the evening it belongs to, so a column can begin after 24:00.</summary>
    private static HeatMapPart HeatMapOf(List<(TimeZoneInfo Zone, UsedDay Used)> days)
    {
        var cells = new Dictionary<(DayOfWeek Day, int Column), (int Booked, int All)>();
        var columns = new SortedSet<int>();
        foreach (var (zone, used) in days)
        {
            var date = used.Day.Date;
            if (used.Day is { OpensAt: { } opensAt, ClosesAt: { } closesAt })
            {
                columns.Add(ColumnOf(opensAt));
                columns.Add(ColumnOf(closesAt.AddMinutes(-Span.StepMinutes)));
            }

            foreach (var step in used.All)
            {
                var key = (date.DayOfWeek, ColumnOf(step.At));
                var (booked, all) = cells.GetValueOrDefault(key);
                cells[key] = (booked + (used.Booked.Contains(step) ? 1 : 0), all + 1);
                columns.Add(key.Item2);
            }

            int ColumnOf(DateTimeOffset at) =>
                (int)((TimeZoneInfo.ConvertTime(at, zone).DateTime - date.ToDateTime(TimeOnly.MinValue)).TotalHours / HoursOfColumn);
        }

        int[] range = columns.Count == 0 ? [] : [.. Enumerable.Range(columns.Min, columns.Max - columns.Min + 1)];
        return new HeatMapPart(
            [.. range.Select(c => new ColumnPart($"{c * HoursOfColumn % 24:00}:00", $"{((c + 1) * HoursOfColumn - 1) % 24 + 1:00}:00"))],
            [
                .. Enumerable.Range(1, 7).Select(d => (DayOfWeek)(d % 7)).Select(day => new RowPart(
                    day.ToString(),
                    [.. range.Select(c => cells.TryGetValue((day, c), out var cell) ? UsedDay.Percent(cell.Booked, cell.All) : null)])),
            ]);
    }

    private static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static IEnumerable<DateOnly> DaysBetween(DateOnly from, DateOnly to) =>
        Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays);

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("owner/analytics", async (
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("7, 30 or 90")] int days = 30,
                    Guid? complexId = null) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, days, complexId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Owner: analytics")
                .RequireAuthorization(Policies.Owner)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
