using Bookings.Data;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Timers;

/// <summary>Timer <c>BookingEnded</c> (T8), scheduled at the confirmation for the end of the period + 60 s.</summary>
internal sealed class BookingEndedTimer(
    BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, BookingTransitions transitions, TimeProvider clock)
{
    public async Task RunAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await transitions.CompleteAsync(bookingId, clock.GetUtcNow(), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
