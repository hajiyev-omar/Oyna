using Bookings.Data;
using Bookings.Domain;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Bookings.Features.Owner;

/// <summary>
/// What was for sale and what was booked at one complex, the one definition for O-04 and O-14. Held slots are no bookings. Closed time is not
/// for sale; a booking that stayed inside counts.
/// </summary>
internal sealed class UsedTime
{
    private readonly Dictionary<DateOnly, ScheduleDay> _days;
    private readonly IReadOnlyList<ScheduleField> _fields;
    private readonly ILookup<(Guid FieldId, DateOnly Day), SchedulePeriod> _notForSale;
    private readonly ILookup<DateOnly, BookedHour> _bookings;
    private readonly ILookup<Guid, Closing> _closings;

    private UsedTime(ComplexSchedule schedule, IReadOnlyList<BookedHour> bookings, IReadOnlyList<Closing> closings)
    {
        _days = schedule.Days.ToDictionary(d => d.Date);
        _fields = schedule.Fields;
        _notForSale = schedule.Fields.SelectMany(f => f.NotForSale.Select(p => (Key: (f.Id, p.Day), Period: p))).ToLookup(p => p.Key, p => p.Period);
        _bookings = bookings.ToLookup(b => DayOf(schedule.Days, b.Time.From));
        _closings = closings.ToLookup(c => c.FieldId);
    }

    /// <summary>For all days of the schedule.</summary>
    public static async Task<UsedTime> ReadAsync(BookingsDbContext db, ComplexSchedule schedule, CancellationToken cancellationToken)
    {
        Guid[] fieldIds = [.. schedule.Fields.Select(f => f.Id)];
        var time = new Span(schedule.Days[0].From, schedule.Days[^1].To);
        var period = time.ToRange();
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => fieldIds.Contains(b.FieldId) && b.Period.Overlaps(period)
                && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed))
            .Select(b => new { b.FieldId, b.Period, b.Kind, b.PriceMinor, b.CreatedAt })
            .ToListAsync(cancellationToken);
        return new UsedTime(
            schedule,
            [
                .. bookings.Select(b => new BookedHour(b.FieldId, Span.Of(b.Period), b.Kind, b.PriceMinor, b.CreatedAt))
                    .Where(b => b.Time.From >= time.From),
            ],
            await db.Closings.ActiveIn(fieldIds, time).ToListAsync(cancellationToken));
    }

    /// <param name="madeBy">What was booked and closed until then.</param>
    public UsedDay On(DateOnly date, DateTimeOffset madeBy)
    {
        var day = _days[date];
        var bookings = _bookings[date].Where(b => b.CreatedAt <= madeBy).ToList();
        var forSale = new HashSet<(Guid, DateTimeOffset)>();
        if (day is { OpensAt: { } opensAt, ClosesAt: { } closesAt })
        {
            var open = new Span(opensAt, closesAt);
            foreach (var field in _fields)
            {
                var closed = _notForSale[(field.Id, date)].Select(p => new Span(p.StartsAt, p.EndsAt))
                    .Concat(_closings[field.Id].Where(c => c.CreatedAt <= madeBy && c.Time.Overlaps(open)).Select(c => c.Time))
                    .ToList();
                forSale.UnionWith(open.Steps().Where(at => !closed.Any(c => c.From <= at && at < c.To)).Select(at => (field.Id, at)));
            }
        }

        return new UsedDay(day, bookings, [.. bookings.SelectMany(b => b.Time.Steps().Select(at => (b.FieldId, at)))], forSale);
    }

    private static DateOnly DayOf(IReadOnlyList<ScheduleDay> days, DateTimeOffset at)
    {
        // Days follow each other without gaps.
        var (low, high) = (0, days.Count - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            (low, high) = days[middle].From <= at ? (middle, high) : (low, middle - 1);
        }

        return days[low].Date;
    }
}

internal sealed record BookedHour(Guid FieldId, Span Time, BookingKind Kind, long PriceMinor, DateTimeOffset CreatedAt);

/// <param name="Booked">Half hours, also outside the opening hours.</param>
/// <param name="ForSale">Half hours, booked or not.</param>
internal sealed record UsedDay(
    ScheduleDay Day,
    IReadOnlyList<BookedHour> Bookings,
    HashSet<(Guid FieldId, DateTimeOffset At)> Booked,
    HashSet<(Guid FieldId, DateTimeOffset At)> ForSale)
{
    /// <summary>Everything that could have been booked.</summary>
    public IEnumerable<(Guid FieldId, DateTimeOffset At)> All => Booked.Union(ForSale);

    /// <summary>Games of championships bring no money.</summary>
    public long IncomeMinor => Bookings.Where(b => b.Kind != BookingKind.Championship).Sum(b => b.PriceMinor);

    /// <summary>Null when there was nothing to book.</summary>
    public static int? Percent(int booked, int all) =>
        all == 0 ? null : (int)Math.Round(100.0 * booked / all, MidpointRounding.AwayFromZero);
}
