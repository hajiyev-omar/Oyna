using Fields.Contracts;

namespace Fields.Domain;

/// <summary>The days of a complex as its staff count them: a night after midnight belongs to the day that opened.</summary>
/// <param name="hoursOn">The opening hours of the week as they were on a day.</param>
internal sealed class WorkingDays(TimeZoneInfo zone, Func<DateOnly, IReadOnlyCollection<OpeningHours>> hoursOn)
{
    public WorkingDays(TimeZoneInfo zone, IReadOnlyCollection<OpeningHours> hours)
        : this(zone, _ => hours)
    {
    }

    /// <summary>A day begins when the one before has closed, but not before midnight.</summary>
    public ScheduleDay Of(DateOnly date)
    {
        var open = HoursOf(date);
        return new ScheduleDay(
            date,
            Begins(date),
            Begins(date.AddDays(1)),
            open is null ? null : TimeAt(date, open.OpensAt),
            open is null ? null : TimeAt(date, open.ClosesAt));
    }

    public DateOnly At(DateTimeOffset at)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        return at < Begins(date) ? date.AddDays(-1) : date;
    }

    /// <summary>Open half hours without a price, joined.</summary>
    public IEnumerable<SchedulePeriod> NotForSale(DateOnly date, IReadOnlyCollection<HourPrice> prices)
    {
        if (HoursOf(date) is not { } open)
        {
            yield break;
        }

        int? from = null;
        for (var minute = open.OpensAt; minute <= open.ClosesAt; minute += LocalHours.Step)
        {
            var isHole = minute < open.ClosesAt
                && !prices.Any(p => p.Day == date.DayOfWeek && p.FromMinute <= minute && minute < p.ToMinute);
            if (isHole)
            {
                from ??= minute;
            }
            else if (from is { } start)
            {
                yield return new SchedulePeriod(date, TimeAt(date, start), TimeAt(date, minute));
                from = null;
            }
        }
    }

    private DateTimeOffset Begins(DateOnly date) =>
        TimeAt(date, Math.Max(0, (HoursOf(date.AddDays(-1))?.ClosesAt ?? 0) - LocalHours.Day));

    private OpeningHours? HoursOf(DateOnly date) => hoursOn(date).FirstOrDefault(h => h.Day == date.DayOfWeek);

    private DateTimeOffset TimeAt(DateOnly date, int minute)
    {
        var local = date.ToDateTime(TimeOnly.MinValue).AddMinutes(minute);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
