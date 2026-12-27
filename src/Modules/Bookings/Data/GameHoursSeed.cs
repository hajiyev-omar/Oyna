using Bookings.Domain;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// The bookings of the seeded championship games: what T12 does, but also in the past and without an answer. An hour that was asked for
/// before, by this step or by an admin, is left alone.
/// </summary>
internal static class GameHoursSeed
{
    public static async Task RunAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        BookingTransitions transitions,
        IFieldsQueries fields,
        IReadOnlyList<(Guid GameId, long RequestNo, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)> hours,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var gameIds = hours.Select(h => h.GameId).ToList();
        var slots = await db.GameSlots.Where(s => gameIds.Contains(s.GameId)).ToDictionaryAsync(s => s.GameId, cancellationToken);
        foreach (var (gameId, requestNo, fieldId, startsAt, endsAt) in hours)
        {
            var slot = slots.GetValueOrDefault(gameId);
            if (slot?.RequestNo >= requestNo)
            {
                continue;
            }

            if (slot is null)
            {
                slot = new GameSlot(gameId);
                db.GameSlots.Add(slot);
            }
            else if (slot.BookingId is { } old
                && await db.Bookings.AnyAsync(b => b.Id == old && b.Period.UpperBound > now.UtcDateTime, cancellationToken))
            {
                await transitions.CancelAsync(old, CancelReason.ByAdmin, now, cancellationToken);
            }

            var quote = await fields.GetSlotQuoteAsync(fieldId, startsAt, endsAt, cancellationToken);
            var isOver = endsAt <= now;
            var booking = Booking.ForGame(
                Guid.NewGuid(), fieldId, quote.OwnerId, startsAt, endsAt, quote.PriceMinor, isOver ? startsAt.AddDays(-2) : now);
            var entry = db.Bookings.Add(booking);
            if (isOver)
            {
                entry.Property(b => b.Status).CurrentValue = BookingStatus.Completed;
                entry.Property(b => b.Version).CurrentValue = 2;
            }
            else
            {
                await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), endsAt + Booking.TimerDelay);
            }

            slot.Answer(requestNo, booking.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
