using Bookings.Contracts;
using Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// The transitions after a hold: T2, T8 to T11 and T13. Each is a conditional UPDATE, so a repeated or late message finds 0 rows
/// and does nothing. Runs inside the caller's transaction.
/// </summary>
internal sealed class BookingTransitions(BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox)
{
    /// <summary>T2. The end of the hold does not matter here: <c>CreateMatch</c> has checked it under the shared locks.</summary>
    public async Task ConfirmAsync(Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await MoveAsync(bookingId, [BookingStatus.Held], BookingStatus.Confirmed, null, now, cancellationToken) is { } booking)
        {
            await outbox.ScheduleAsync(new BookingsModule.BookingEnded(bookingId), booking.EndsAt + Booking.TimerDelay);
        }
    }

    /// <summary>T8, not before the end of the period.</summary>
    public async Task CompleteAsync(Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcNow = now.UtcDateTime;
        if (await db.Bookings.AnyAsync(b => b.Id == bookingId && b.Period.UpperBound <= utcNow, cancellationToken)
            && await MoveAsync(bookingId, [BookingStatus.Confirmed], BookingStatus.Completed, null, now, cancellationToken) is { } booking)
        {
            await outbox.PublishAsync(new BookingCompletedV1(Guid.NewGuid(), now, booking.Version, bookingId, booking.OwnerId));
        }
    }

    /// <summary>T9 to T11 and T13. From Held too: the cancellation of a match can overtake its creation, and it wins.</summary>
    /// <param name="note">T10: what the owner or the admin tells the players.</param>
    /// <param name="closing">T10 by closing the time: players see why instead of a note.</param>
    public async Task CancelAsync(
        Guid bookingId, CancelReason reason, DateTimeOffset now, CancellationToken cancellationToken,
        string? note = null, ClosingReason? closing = null)
    {
        BookingStatus[] from = [BookingStatus.Held, BookingStatus.Confirmed];
        if (await MoveAsync(bookingId, from, BookingStatus.Cancelled, reason, now, cancellationToken) is { } booking)
        {
            await outbox.PublishAsync(new BookingCancelledV1(Guid.NewGuid(), now, booking.Version, bookingId, reason.ToString(), note, closing?.ToString()));
        }
    }

    private async Task<Booking?> MoveAsync(
        Guid bookingId, BookingStatus[] from, BookingStatus to, CancelReason? reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changed = await db.Bookings
            .Where(b => b.Id == bookingId && from.Contains(b.Status))
            .ExecuteUpdateAsync(set => set
                .SetProperty(b => b.Status, to)
                .SetProperty(b => b.CancelReason, reason)
                .SetProperty(b => b.Version, b => b.Version + 1)
                .SetProperty(b => b.UpdatedAt, now), cancellationToken);
        return changed == 0 ? null : await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == bookingId, cancellationToken);
    }
}
