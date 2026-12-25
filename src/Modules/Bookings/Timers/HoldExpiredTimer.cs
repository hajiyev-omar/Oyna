using Bookings.Data;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Timers;

/// <summary>
/// Timer <c>HoldExpired</c> (T3), scheduled by HoldSlot for <c>hold_expires_at + 60 s</c>. State is the truth (rule 8):
/// the booking changes only if it is still <c>Held</c> and overdue now; confirmed, cancelled, lazily expired or early runs
/// find 0 rows and do nothing, so a duplicate or replayed message is harmless.
/// </summary>
internal sealed class HoldExpiredTimer(
    BookingsDbContext db,
    IDbContextOutbox<BookingsDbContext> outbox,
    HoldExpiry expiry,
    TimeProvider clock)
{
    /// <returns>True when this run expired the booking.</returns>
    public async Task<bool> RunAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var expired = await expiry.ExpireAsync(bookingId, clock.GetUtcNow(), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
        return expired == 1;
    }
}
