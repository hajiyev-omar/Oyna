using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Settings.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// Slots of the seeded matches. The coming ones are added again when all of the last time are over, so a demo never shows
/// only the past; the past ones are added once. A slot that is busy is skipped.
/// </summary>
internal static class DevelopmentSeed
{
    private const string IdPrefix = "5eed0000-0000-4000-c000-";

    /// <summary>Specs from this index on are in the past.</summary>
    private const int FirstPast = 100;

    /// <param name="Index">The matches of the seed are known by it.</param>
    /// <param name="Captain">Index of the seeded player.</param>
    /// <param name="Hour">Start in Baku, one hour long.</param>
    private sealed record Spec(int Index, string FieldId, int Captain, int Days, int Hour, BookingStatus Status);

    private static readonly Spec[] Specs =
    [
        new(0, "5eed0000-0000-4000-8000-000000000101", 0, 3, 21, BookingStatus.Confirmed),
        new(1, "5eed0000-0000-4000-8000-000000000202", 6, 2, 19, BookingStatus.Confirmed),
        new(2, "5eed0000-0000-4000-8000-000000000103", 5, 5, 20, BookingStatus.Confirmed),
        new(3, "5eed0000-0000-4000-8000-000000000301", 1, 4, 20, BookingStatus.Confirmed),
        new(FirstPast, "5eed0000-0000-4000-8000-000000000101", 0, -7, 21, BookingStatus.Completed),
        new(FirstPast + 1, "5eed0000-0000-4000-8000-000000000202", 0, -4, 20, BookingStatus.Cancelled),
    ];

    /// <summary>All seeded bookings by the index of their match, also those of an earlier run.</summary>
    public static async Task<IReadOnlyList<(int Index, Guid BookingId)>> RunAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        IFieldsQueries fields,
        PlatformSettings platform,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var utcNow = now.UtcDateTime;
        var present = await db.Bookings.FromSql($"SELECT *, xmin FROM bookings.bookings WHERE id::text LIKE {IdPrefix + "%"}")
            .Select(b => new { b.Id, IsOver = b.Period.UpperBound <= utcNow })
            .ToListAsync(cancellationToken);
        var hasComing = present.Any(b => !b.IsOver);
        var hasPast = present.Any(b => IndexOf(b.Id) >= FirstPast);

        var seeded = present.Select(b => (IndexOf(b.Id), b.Id)).ToList();
        foreach (var spec in Specs.Where(s => s.Index >= FirstPast ? !hasPast : !hasComing))
        {
            if (await AddAsync(db, outbox, fields, platform, spec, playerIds[spec.Captain], now, cancellationToken) is { } id)
            {
                seeded.Add((spec.Index, id));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return seeded;
    }

    private static int IndexOf(Guid id) =>
        int.Parse(id.ToString().AsSpan(IdPrefix.Length, 4), System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<Guid?> AddAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        IFieldsQueries fields,
        PlatformSettings platform,
        Spec spec,
        Guid captainId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var fieldId = Guid.Parse(spec.FieldId);
        var day = DateOnly.FromDateTime(BakuTime.Local(now).DateTime).AddDays(spec.Days);
        var startsAt = BakuTime.DayStart(day).AddHours(spec.Hour);
        var endsAt = startsAt.AddHours(1);
        var quote = await fields.GetSlotQuoteAsync(fieldId, startsAt, endsAt, cancellationToken);
        var period = new NpgsqlRange<DateTime>(startsAt.UtcDateTime, true, endsAt.UtcDateTime, false);
        if (quote.Status != SlotQuoteStatus.Available
            || await db.Bookings.AnyAsync(
                b => b.FieldId == fieldId && b.Period.Overlaps(period)
                    && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Expired,
                cancellationToken))
        {
            return null;
        }

        var id = Guid.Parse($"{IdPrefix}{spec.Index:D4}{day:yyyyMMdd}");
        var heldAt = spec.Index >= FirstPast ? startsAt.AddDays(-5) : now.AddHours(-1);
        var booking = Booking.Hold(id, fieldId, quote.OwnerId, captainId, startsAt, endsAt, quote.PriceMinor, heldAt, platform).Value;
        var entry = db.Bookings.Add(booking);
        entry.Property(b => b.Status).CurrentValue = spec.Status;
        entry.Property(b => b.CancelReason).CurrentValue = spec.Status == BookingStatus.Cancelled ? CancelReason.NotGathered : null;
        entry.Property(b => b.Version).CurrentValue = spec.Status == BookingStatus.Confirmed ? 2 : 3;
        await db.SaveChangesAsync(cancellationToken);
        if (spec.Status == BookingStatus.Confirmed)
        {
            await outbox.ScheduleAsync(new BookingsModule.BookingEnded(id), endsAt + Booking.TimerDelay);
        }

        return id;
    }
}
