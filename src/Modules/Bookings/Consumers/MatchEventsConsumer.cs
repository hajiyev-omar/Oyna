using Bookings.Data;
using Bookings.Domain;
using Matches.Contracts;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Consumers;

/// <summary>T2 and T9: the booking follows its match. The two events can arrive in any order.</summary>
internal sealed class MatchEventsConsumer(
    BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, BookingTransitions transitions, TimeProvider clock)
{
    public Task HandleAsync(MatchCreatedV1 message, CancellationToken cancellationToken) =>
        InTransactionAsync(now => transitions.ConfirmAsync(message.BookingId, now, cancellationToken), cancellationToken);

    public Task HandleAsync(MatchCancelledV1 message, CancellationToken cancellationToken) =>
        InTransactionAsync(
            now => transitions.CancelAsync(message.BookingId, Enum.Parse<CancelReason>(message.Reason), now, cancellationToken),
            cancellationToken);

    private async Task InTransactionAsync(Func<DateTimeOffset, Task> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await change(clock.GetUtcNow());
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
