using Bookings.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Championships.Contracts;
using Common.Data;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Consumers;

/// <summary>
/// T12 and T13: the hours of the games of championships. The messages of one game wait for each other on its row, and only a higher
/// number than the last one does something. Everyone who takes an hour holds the lock of the field, so looking for a free hour is
/// safe; <c>ex_bookings_no_overlap</c> stays as the guarantee.
/// </summary>
internal sealed class GameSlotConsumer(
    BookingsDbContext db,
    IDbContextOutbox<BookingsDbContext> outbox,
    BookingTransitions transitions,
    HoldExpiry expiry,
    IFieldsQueries fields,
    TimeProvider clock)
{
    public async Task HandleAsync(GameSlotRequestedV1 message, CancellationToken cancellationToken)
    {
        var quote = await fields.GetSlotQuoteAsync(message.FieldId, message.StartsAt, message.EndsAt, cancellationToken);
        await ChangeAsync(message.GameId, message.Version, async (slot, now) =>
        {
            var old = slot.BookingId;
            var reason = await TakeAsync(slot, message, quote, now, cancellationToken);
            if (reason is not null)
            {
                slot.Answer(message.Version, old);
                await outbox.PublishAsync(new GameSlotRefusedV1(Guid.NewGuid(), now, message.Version, message.GameId, reason));
            }
        }, cancellationToken);
    }

    public Task HandleAsync(GameSlotReleasedV1 message, CancellationToken cancellationToken) =>
        ChangeAsync(message.GameId, message.Version, async (slot, now) =>
        {
            if (slot.BookingId is { } old)
            {
                await transitions.CancelAsync(old, CancelReason.ByAdmin, now, cancellationToken);
            }

            slot.Answer(message.Version, bookingId: null);
        }, cancellationToken);

    /// <summary>The new hour and the end of the old one, both or none. Returns why not.</summary>
    private async Task<string?> TakeAsync(
        GameSlot slot, GameSlotRequestedV1 message, FieldSlotQuote quote, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (quote.Status != SlotQuoteStatus.Available)
        {
            return quote.Status switch
            {
                SlotQuoteStatus.OutsideOpeningHours => nameof(SlotQuoteStatus.OutsideOpeningHours),
                SlotQuoteStatus.TooFarAhead => nameof(SlotQuoteStatus.TooFarAhead),
                _ => "FieldNotSuitable",
            };
        }

        // Freeing the old hour needs no lock of its field: a player who comes a moment earlier finds it taken.
        await db.Database.LockFieldAsync(message.FieldId, cancellationToken);
        await expiry.ExpireOverdueAsync(message.FieldId, now, cancellationToken);
        var period = new NpgsqlRange<DateTime>(message.StartsAt.UtcDateTime, true, message.EndsAt.UtcDateTime, false);
        if (await db.Bookings.AnyAsync(
                b => b.FieldId == message.FieldId && b.Period.Overlaps(period) && b.Id != slot.BookingId
                    && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Expired,
                cancellationToken)
            || await db.Closings.ActiveIn([message.FieldId], new Span(message.StartsAt, message.EndsAt)).AnyAsync(cancellationToken))
        {
            return "SlotTaken";
        }

        if (slot.BookingId is { } old)
        {
            await transitions.CancelAsync(old, CancelReason.ByAdmin, now, cancellationToken);
        }

        var booking = Booking.ForGame(
            Guid.NewGuid(), message.FieldId, quote.OwnerId, message.StartsAt, message.EndsAt, quote.PriceMinor, now);
        db.Bookings.Add(booking);
        slot.Answer(message.Version, booking.Id);
        await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), booking.EndsAt + Booking.TimerDelay);
        await outbox.PublishAsync(new GameSlotTakenV1(Guid.NewGuid(), now, message.Version, message.GameId, booking.Id));
        return null;
    }

    private async Task ChangeAsync(
        Guid gameId, long requestNo, Func<GameSlot, DateTimeOffset, Task> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO bookings.game_slots (game_id, request_no) VALUES ({gameId}, 0) ON CONFLICT DO NOTHING", cancellationToken);
        var slot = (await db.GameSlots.FromSql($"SELECT * FROM bookings.game_slots WHERE game_id = {gameId} FOR UPDATE")
            .ToListAsync(cancellationToken)).Single();
        if (requestNo <= slot.RequestNo)
        {
            return;
        }

        await change(slot, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
