using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// What the calendar of the first complex shows tomorrow besides matches and a championship game: an own booking that repeats every week, a
/// closed period and a slot that is held now. Each is added when tomorrow has none, so every day of a demo has all states. And a coming own booking
/// on the field that is switched off: it stays.
/// </summary>
internal static class OwnerSeed
{
    private const string OwnPrefix = "5eed0000-0000-4000-c002-";
    private const string SwitchedOffPrefix = "5eed0000-0000-4000-c003-";
    private const int Weeks = 4;
    private const int ClosedHours = 3;
    private const long OwnPriceMinor = 5000;

    private static readonly Guid OwnField = Guid.Parse("5eed0000-0000-4000-8000-000000000101");
    private static readonly Guid ClosedField = Guid.Parse("5eed0000-0000-4000-8000-000000000103");
    private static readonly Guid SwitchedOffField = Guid.Parse("5eed0000-0000-4000-8000-000000000203");

    /// <summary>The first hours are kept free by <see cref="ScheduleSeed"/>. The others are for a database that was filled before.</summary>
    private static readonly int[] OwnHours = [18, 17, 16, 15, 14, 13, 12, 11, 10, 9, 8];
    private static readonly int[] ClosedFrom = [13, 9, 10, 11, 12, 14];
    private static readonly int[] HoldHours = [18, 19, 21, 22, 16, 12, 11, 10, 9, 8];

    /// <summary>Hours that other seeds leave alone on every day to come.</summary>
    public static bool IsHourOfOwner(Guid fieldId, int hour) =>
        (fieldId == OwnField && hour == OwnHours[0])
        || (fieldId == ClosedField && (hour == HoldHours[0] || (hour >= ClosedFrom[0] && hour < ClosedFrom[0] + ClosedHours)));

    public static async Task RunAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        HoldExpiry expiry,
        IFieldsQueries fields,
        PlatformSettings platform,
        Guid ownerId,
        Guid playerId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tomorrow = BakuTime.DateOf(now).AddDays(1);
        await AddOwnAsync(db, outbox, ownerId, tomorrow, now, cancellationToken);
        await AddOnSwitchedOffFieldAsync(db, outbox, ownerId, tomorrow.AddDays(2), now, cancellationToken);
        await AddClosingAsync(db, ownerId, tomorrow, now, cancellationToken);
        await AddHoldAsync(db, outbox, expiry, fields, platform, playerId, tomorrow, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }

    private static async Task AddOwnAsync(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, Guid ownerId, DateOnly tomorrow, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // One of any earlier series is enough. A cancelled one stays cancelled.
        var day = tomorrow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        if (await db.Bookings.FromSql($"SELECT *, xmin FROM bookings.bookings WHERE id::text LIKE {OwnPrefix + "%" + day}").AnyAsync(cancellationToken))
        {
            return;
        }

        var hours = new List<int>();
        foreach (var hour in OwnHours)
        {
            if (!await DevelopmentSeed.IsBusyAsync(db, OwnField, At(tomorrow, hour), At(tomorrow, hour + 1), cancellationToken))
            {
                hours.Add(hour);
                break;
            }
        }

        var seriesId = Guid.NewGuid();
        foreach (var (hour, week) in hours.SelectMany(h => Enumerable.Range(0, Weeks).Select(w => (h, w))))
        {
            var date = tomorrow.AddDays(7 * week);
            var (startsAt, endsAt) = (At(date, hour), At(date, hour + 1));
            if (await DevelopmentSeed.IsBusyAsync(db, OwnField, startsAt, endsAt, cancellationToken))
            {
                continue;
            }

            await AddOwnAsync(
                db, outbox,
                Booking.ForOwner(Guid.Parse($"{OwnPrefix}{week:D4}{date:yyyyMMdd}"), OwnField, ownerId, startsAt, endsAt, OwnPriceMinor, now),
                seriesId, ("Rauf Həsənov", "+994500009001", "Ofis komandası, daimi müştəri"), now);
        }
    }

    private static async Task AddOwnAsync(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, Booking booking, Guid seriesId,
        (string Name, string Phone, string Note) customer, DateTimeOffset now)
    {
        db.Bookings.Add(booking);
        db.OwnBookings.Add(new OwnBooking
        {
            BookingId = booking.Id, SeriesId = seriesId, CustomerName = customer.Name, CustomerPhone = customer.Phone, Note = customer.Note,
        });
        db.Actions.Add(OwnerAction.Of(OwnerActionType.OwnBookingCreated, new Actor(booking.OwnerId, ActorRole.Owner), now, booking.Id));
        await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), booking.EndsAt + Booking.TimerDelay);
    }

    /// <summary>Made before the field was switched off. When it is over, the next run adds another.</summary>
    private static async Task AddOnSwitchedOffFieldAsync(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, Guid ownerId, DateOnly day, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (startsAt, endsAt, utcNow) = (At(day, 19), At(day, 20), now.UtcDateTime);
        if (await db.Bookings.FromSql($"SELECT *, xmin FROM bookings.bookings WHERE id::text LIKE {SwitchedOffPrefix + "%"}")
                .AnyAsync(b => b.Period.UpperBound > utcNow, cancellationToken)
            || await DevelopmentSeed.IsBusyAsync(db, SwitchedOffField, startsAt, endsAt, cancellationToken))
        {
            return;
        }

        await AddOwnAsync(
            db, outbox,
            Booking.ForOwner(Guid.Parse($"{SwitchedOffPrefix}0000{day:yyyyMMdd}"), SwitchedOffField, ownerId, startsAt, endsAt, OwnPriceMinor, now),
            Guid.NewGuid(), ("Nigar Əliyeva", "+994500009002", "Məktəb komandası"), now);
    }

    private static async Task AddClosingAsync(
        BookingsDbContext db, Guid ownerId, DateOnly tomorrow, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Closings.ActiveIn([ClosedField], new Span(At(tomorrow, 0), At(tomorrow, 24))).AnyAsync(cancellationToken))
        {
            return;
        }

        // Closing keeps bookings, so the period with the fewest of them shows it best.
        var (from, fewest) = (ClosedFrom[0], int.MaxValue);
        foreach (var hour in ClosedFrom)
        {
            var busy = 0;
            for (var at = hour; at < hour + ClosedHours; at++)
            {
                busy += await DevelopmentSeed.IsBusyAsync(db, ClosedField, At(tomorrow, at), At(tomorrow, at + 1), cancellationToken) ? 1 : 0;
            }

            if (busy < fewest)
            {
                (from, fewest) = (hour, busy);
            }
        }

        var closing = Closing.Create(
            ClosedField, new Span(At(tomorrow, from), At(tomorrow, from + ClosedHours)), ClosingReason.Repair, "Torun dəyişdirilməsi", ownerId, now);
        db.Closings.Add(closing);
        db.Actions.Add(OwnerAction.Of(
            OwnerActionType.TimeClosed, new Actor(ownerId, ActorRole.Owner), now, closingId: closing.Id, reason: closing.Reason.ToString()));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Runs out as any other, so every run adds it again. "Saxlanılır" is seen for the first minutes of a demo.</summary>
    private static async Task AddHoldAsync(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, HoldExpiry expiry, IFieldsQueries fields, PlatformSettings platform,
        Guid playerId, DateOnly tomorrow, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await expiry.ExpireOverdueAsync(ClosedField, playerId, now, cancellationToken);
        if (await db.Bookings.AnyAsync(b => b.HeldBy == playerId && b.Status == BookingStatus.Held, cancellationToken))
        {
            return;
        }

        foreach (var hour in HoldHours)
        {
            var (startsAt, endsAt) = (At(tomorrow, hour), At(tomorrow, hour + 1));
            var quote = await fields.GetSlotQuoteAsync(ClosedField, startsAt, endsAt, cancellationToken);
            if (quote.Status != SlotQuoteStatus.Available
                || await DevelopmentSeed.IsBusyAsync(db, ClosedField, startsAt, endsAt, cancellationToken))
            {
                continue;
            }

            var hold = Booking.Hold(Guid.NewGuid(), ClosedField, quote.OwnerId, playerId, startsAt, endsAt, quote.PriceMinor, now, platform).Value;
            db.Bookings.Add(hold);
            await outbox.ScheduleAsync(new BookingsModule.HoldExpired(hold.Id), hold.HoldExpiresAt!.Value + Booking.TimerDelay);
            return;
        }
    }

    private static DateTimeOffset At(DateOnly day, int hour) => BakuTime.DayStart(day).AddHours(hour);
}
