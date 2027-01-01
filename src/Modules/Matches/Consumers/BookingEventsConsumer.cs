using Bookings.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Matches.Consumers;

/// <summary>
/// The match follows its booking. A match that is cancelled already stays as it is: its own cancellation comes back here
/// as <see cref="BookingCancelledV1"/>. A booking without a match is somebody's released or expired hold.
/// </summary>
internal sealed class BookingEventsConsumer(MatchesDbContext db, MatchStore store, ResultStore results, TimeProvider clock)
{
    public Task HandleAsync(BookingCancelledV1 message, CancellationToken cancellationToken) =>
        ChangeActiveAsync(
            message.BookingId,
            lobby => lobby.Cancel(
                Enum.Parse<CancelReason>(message.Reason), clock.GetUtcNow(), message.Note, message.ClosingReason),
            cancellationToken);

    public Task HandleAsync(BookingExpiredV1 message, CancellationToken cancellationToken) =>
        ChangeActiveAsync(message.BookingId, lobby => lobby.Cancel(CancelReason.HoldExpired, clock.GetUtcNow()), cancellationToken);

    /// <summary>The match is over, and its result waits for the scores.</summary>
    public async Task HandleAsync(BookingCompletedV1 message, CancellationToken cancellationToken)
    {
        if (await FindAsync(message.BookingId, cancellationToken) is { } id)
        {
            await results.ChangeAsync(id, sheet =>
            {
                if (sheet.Match.Status == MatchStatus.Active)
                {
                    sheet.Match.Finish();
                }

                return Result.Success();
            }, cancellationToken);
        }
    }

    private async Task ChangeActiveAsync(Guid bookingId, Action<Lobby> change, CancellationToken cancellationToken)
    {
        if (await FindAsync(bookingId, cancellationToken) is not { } id)
        {
            return;
        }

        await store.ChangeAsync(id, playerId: null, lobby =>
        {
            if (lobby.Match.Status == MatchStatus.Active)
            {
                change(lobby);
            }

            return Task.FromResult(Result.Success());
        }, cancellationToken);
    }

    private Task<Guid?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        db.Matches.Where(m => m.BookingId == bookingId).Select(m => (Guid?)m.Id).SingleOrDefaultAsync(cancellationToken);
}
