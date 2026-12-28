using Access.Data;
using Access.Domain;
using Bookings.Contracts;
using Matches.Contracts;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Access.Consumers;

/// <summary>The match was played: looks for no-shows later. A second message makes a second timer, which changes nothing.</summary>
internal sealed class BookingCompletedConsumer(
    AccessDbContext db, IDbContextOutbox<AccessDbContext> outbox, IMatchesQueries matches, IOptions<AccessOptions> options)
{
    public async Task HandleAsync(BookingCompletedV1 message, CancellationToken cancellationToken)
    {
        if (await matches.GetRosterOfBookingAsync(message.BookingId, cancellationToken) is not { IsCancelled: false } match)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await outbox.ScheduleAsync(new AccessModule.NoShowCheck(message.BookingId), match.EndsAt + options.Value.NoShowDelay);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
