using System.Globalization;
using Bookings.Contracts;
using Fields.Contracts;

namespace Fields.Domain;

internal enum HourStatus
{
    Free,
    Taken,
}

/// <param name="Minute">From the midnight that starts the working day, as in <see cref="LocalHours"/>.</param>
/// <param name="PriceMinor">Price of the shortest booking from here.</param>
internal sealed record HourStart(int Minute, DateTimeOffset StartsAt, string Time, long PriceMinor)
{
    public DateTimeOffset EndsAt => StartsAt.AddMinutes(SlotPricing.MinBookingMinutes);

    public bool IsFree(IEnumerable<BusyPeriod> busy) => !busy.Any(b => b.StartsAt < EndsAt && StartsAt < b.EndsAt);
}

/// <summary>The starts a player may choose on one working day. A hint: the hold checks everything again.</summary>
internal static class FreeHours
{
    /// <summary>How far ahead hours are shown and can be held. Counted by the working day, not by the start.</summary>
    public const int MaxDaysAhead = 60;

    /// <summary>
    /// True when no working day of the search has this start. After the last day only its own night is left.
    /// </summary>
    public static bool IsTooFarAhead(
        TimeZoneInfo zone, IReadOnlyCollection<OpeningHours> hours, DateTimeOffset startsAt, DateTimeOffset now)
    {
        var last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime).AddDays(MaxDaysAhead);
        var start = TimeZoneInfo.ConvertTime(startsAt, zone);
        var date = DateOnly.FromDateTime(start.DateTime);
        if (date <= last)
        {
            return false;
        }

        var nightMinute = (int)start.TimeOfDay.TotalMinutes + LocalHours.Day;
        return date > last.AddDays(1)
            || !hours.Any(h => h.Day == last.DayOfWeek && h.OpensAt <= nightMinute && nightMinute < h.ClosesAt);
    }

    /// <param name="earliest">Now and the minimum lead time; the same bound as in the hold.</param>
    public static List<HourStart> Starts(
        TimeZoneInfo zone,
        IReadOnlyCollection<OpeningHours> hours,
        IReadOnlyCollection<HourPrice> prices,
        DateOnly date,
        DateTimeOffset earliest)
    {
        var starts = new List<HourStart>();
        if (hours.FirstOrDefault(h => h.Day == date.DayOfWeek) is not { } open)
        {
            return starts;
        }

        var midnight = date.ToDateTime(TimeOnly.MinValue);
        for (var minute = open.OpensAt; minute < open.ClosesAt; minute += LocalHours.Step)
        {
            var local = midnight.AddMinutes(minute);
            var startsAt = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
            if (startsAt < earliest)
            {
                continue;
            }

            // The rule of the hold itself, so that a free hour is never refused for its time.
            var (status, price) = SlotPricing.Quote(
                zone, hours, prices, startsAt, startsAt.AddMinutes(SlotPricing.MinBookingMinutes));
            if (status == SlotQuoteStatus.Available)
            {
                starts.Add(new HourStart(minute, startsAt, local.ToString("HH:mm", CultureInfo.InvariantCulture), price));
            }
        }

        return starts;
    }
}
