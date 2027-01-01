using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// Ordinary bookings for the chart of the dashboard and for the 90 days of O-14 with the 90 before, until some days ahead. They have no match, which
/// the real flow never does: a match would change ratings and no-shows. The same slot always gets the same answer, so running it again
/// adds only what is missing. The hours of the matches of <see cref="DevelopmentSeed"/> and of championship games stay free, those of <see cref="OwnerSeed"/> too, and in the evenings to come so
/// do two fields in two complexes, for a booking that is shown live.
/// </summary>
internal static class ScheduleSeed
{
    public const int DaysAhead = 6;

    private const int DaysBack = 180;

    private const string IdPrefix = "5eed0000-0000-4000-c001-";
    private const int FirstHour = 8;
    private const int LastHour = 23;

    /// <summary>Without №2 of the first complex: the match that is open for entry now takes it, and it is free in the evening.</summary>
    private static readonly Guid[] FieldIds =
    [
        Guid.Parse("5eed0000-0000-4000-8000-000000000101"),
        Guid.Parse("5eed0000-0000-4000-8000-000000000103"),
        FreeInTheEvening,
        Guid.Parse("5eed0000-0000-4000-8000-000000000202"),
        Guid.Parse("5eed0000-0000-4000-8000-000000000301"),
    ];

    /// <summary>In another complex than №2 above.</summary>
    private static Guid FreeInTheEvening => Guid.Parse("5eed0000-0000-4000-8000-000000000201");

    public static async Task RunAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        IFieldsQueries fields,
        PlatformSettings platform,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var today = BakuTime.DateOf(now);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var first = today.AddDays(-DaysBack) < thisMonth.AddMonths(-1) ? today.AddDays(-DaysBack) : thisMonth.AddMonths(-1);
        var last = today.AddDays(DaysAhead);
        var quotes = await QuotesAsync(fields, today.AddDays(1), cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var (from, to) = (BakuTime.DayStart(first).UtcDateTime, BakuTime.DayStart(last.AddDays(1)).UtcDateTime);
        var present = await db.Bookings.AsNoTracking()
            .Where(b => FieldIds.Contains(b.FieldId) && b.Period.UpperBound > from && b.Period.LowerBound < to)
            .Select(b => new { b.Id, b.FieldId, b.Period, b.Status })
            .ToListAsync(cancellationToken);
        var ids = present.Select(b => b.Id).ToHashSet();
        var closings = await db.Closings.ActiveIn(FieldIds, new Span(BakuTime.DayStart(first), BakuTime.DayStart(last.AddDays(1))))
            .ToListAsync(cancellationToken);
        var busy = present.Where(b => b.Status is not (BookingStatus.Cancelled or BookingStatus.Expired))
            .Select(b => (b.FieldId, b.Period))
            .Concat(closings.Select(c => (c.FieldId, c.Period)))
            .ToLookup(b => b.FieldId, b => b.Period);

        var added = new List<Booking>();
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            foreach (var (slot, quote) in quotes)
            {
                if (IsKeptFree(slot, day, today) || Draw(slot, day, ShareOf(day)) is not { } draw)
                {
                    continue;
                }

                var startsAt = BakuTime.DayStart(day).AddHours(slot.Hour);
                var endsAt = startsAt.AddHours(1);
                var madeAt = startsAt - draw.Ahead;
                var id = Guid.Parse($"{IdPrefix}{slot.Field:D2}{slot.Hour:D2}{day:yyyyMMdd}");

                // A booking of the coming days appears when its time to be made has come, as in life.
                if (madeAt > now || ids.Contains(id)
                    || busy[FieldIds[slot.Field]].Any(p => p.LowerBound < endsAt.UtcDateTime && startsAt.UtcDateTime < p.UpperBound))
                {
                    continue;
                }

                var booking = Booking.Hold(
                    id, FieldIds[slot.Field], quote.OwnerId, playerIds[draw.Player % playerIds.Count], startsAt, endsAt, quote.PriceMinor,
                    madeAt, platform).Value;
                var isOver = endsAt <= now;
                var entry = db.Bookings.Add(booking);
                entry.Property(b => b.Status).CurrentValue = isOver ? BookingStatus.Completed : BookingStatus.Confirmed;
                entry.Property(b => b.Version).CurrentValue = isOver ? 3 : 2;
                added.Add(booking);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var booking in added.Where(b => b.Status == BookingStatus.Confirmed))
        {
            await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), booking.EndsAt + Booking.TimerDelay);
        }

        await transaction.CommitAsync(cancellationToken);

        double ShareOf(DateOnly day) => day >= thisMonth ? 1 : day >= thisMonth.AddMonths(-2) ? 0.85 : 0.7;
    }

    /// <param name="Field">Index in <see cref="FieldIds"/>.</param>
    private sealed record Slot(int Field, int Hour)
    {
        public bool IsEvening => Hour is >= 18 and < 23;
    }

    /// <summary>Every day of the seeded complexes has the same hours and prices, so one day answers for all.</summary>
    private static async Task<List<(Slot Slot, FieldSlotQuote Quote)>> QuotesAsync(
        IFieldsQueries fields, DateOnly day, CancellationToken cancellationToken)
    {
        var quotes = new List<(Slot, FieldSlotQuote)>();
        for (var field = 0; field < FieldIds.Length; field++)
        {
            for (var hour = FirstHour; hour <= LastHour; hour++)
            {
                var startsAt = BakuTime.DayStart(day).AddHours(hour);
                var quote = await fields.GetSlotQuoteAsync(FieldIds[field], startsAt, startsAt.AddHours(1), cancellationToken);
                if (quote.Status == SlotQuoteStatus.Available)
                {
                    quotes.Add((new Slot(field, hour), quote));
                }
            }
        }

        return quotes;
    }

    private static bool IsKeptFree(Slot slot, DateOnly day, DateOnly today) =>
        DevelopmentSeed.IsHourOfMatch(FieldIds[slot.Field], slot.Hour)
        || (day >= today && OwnerSeed.IsHourOfOwner(FieldIds[slot.Field], slot.Hour))
        || (slot is { Field: 0, Hour: 19 or 20 } && day >= today)   // the semi-finals of Championships are always tomorrow
        || (slot.IsEvening && day >= today && FieldIds[slot.Field] == FreeInTheEvening);

    /// <summary>Fuller in the evening and at the weekend, and every month a little more than before. Null: nobody plays.</summary>
    private static (TimeSpan Ahead, int Player)? Draw(Slot slot, DateOnly day, double share)
    {
        var random = new Random(unchecked((day.DayNumber * 7919) + (slot.Field * 104_729) + (slot.Hour * 1_299_709)));
        var isWeekend = day.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday;
        var chance = (slot.IsEvening, isWeekend) switch
        {
            (true, true) => 0.95,
            (true, false) => 0.75,
            (false, true) => 0.55,
            (false, false) => 0.3,
        };
        if (random.NextDouble() >= chance * share)
        {
            return null;
        }

        // From two hours to six days before the start, more often late than early.
        var ahead = TimeSpan.FromHours(2) + (TimeSpan.FromDays(6) - TimeSpan.FromHours(2)) * Math.Pow(random.NextDouble(), 2);
        return (ahead, random.Next(1000));
    }
}
