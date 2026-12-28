using Bookings.Contracts;
using Fields.Contracts;

namespace Fields.Domain;

/// <summary>The hours of a complex when all the given fields are taken.</summary>
internal static class FullHours
{
    /// <summary>In steps of half an hour, like bookings. Shorter periods than a booking are left out, and so is the past.</summary>
    /// <param name="fields">The busy periods of every field.</param>
    public static IReadOnlyList<FullPeriod> Of(
        TimeZoneInfo zone,
        IReadOnlyCollection<OpeningHours> hours,
        IReadOnlyList<IReadOnlyCollection<BusyPeriod>> fields,
        DateOnly first,
        DateOnly last,
        DateTimeOffset now)
    {
        var periods = new List<FullPeriod>();
        if (fields.Count == 0)
        {
            return periods;
        }

        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (hours.FirstOrDefault(h => h.Day == day.DayOfWeek) is not { } open)
            {
                continue;
            }

            var midnight = day.ToDateTime(TimeOnly.MinValue);
            DateTimeOffset? from = null;
            for (var minute = open.OpensAt; minute < open.ClosesAt; minute += LocalHours.Step)
            {
                var (start, end) = (At(minute), At(minute + LocalHours.Step));
                var isFull = end > now && fields.All(f => f.Any(b => b.StartsAt < end && start < b.EndsAt));
                if (isFull)
                {
                    from ??= start;
                }
                else
                {
                    Close(start);
                }
            }

            Close(At(open.ClosesAt));

            DateTimeOffset At(int minute)
            {
                var local = midnight.AddMinutes(minute);
                return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
            }

            void Close(DateTimeOffset end)
            {
                if (from is { } start && end - start >= TimeSpan.FromMinutes(SlotPricing.MinBookingMinutes))
                {
                    periods.Add(new FullPeriod(day, start, end));
                }

                from = null;
            }
        }

        return periods;
    }
}
