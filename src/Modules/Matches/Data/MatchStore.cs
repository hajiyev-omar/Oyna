using Access.Contracts;
using Bookings.Contracts;
using Common.Data;
using Matches.Contracts;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Matches.Data;

/// <summary>
/// Every change of a match goes through the lock of its row, one after another: two joins for the last place, a leave
/// against a cancellation, a join against the gathering timer.
/// </summary>
internal sealed class MatchStore(
    MatchesDbContext db, IDbContextOutbox<MatchesDbContext> outbox, IAccessQueries access, IBookingsQueries bookings)
{
    /// <summary>Saves and commits what <paramref name="change"/> did, unless it returned an error.</summary>
    /// <param name="playerId">
    /// The player who may get or lose a place. Locked before the match: the limit covers all matches of the player, and staff
    /// may be letting the player in at this moment.
    /// </param>
    /// <param name="mayCancel">
    /// Needed for <see cref="TryCancelAsync"/>: takes the lock of the field, as the owner does who cancels the booking (T10). Of two
    /// cancellations one decides, and the other sees it.
    /// </param>
    public async Task<Result> ChangeAsync(
        Guid matchId, Guid? playerId, Func<Lobby, Task<Result>> change, CancellationToken cancellationToken, bool mayCancel = false)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (playerId is { } player)
        {
            await db.Database.LockPlayerAsync(player, cancellationToken);
        }

        if (mayCancel)
        {
            var fieldId = await db.Matches.Where(m => m.Id == matchId).Select(m => m.FieldId).SingleOrDefaultAsync(cancellationToken);
            await db.Database.LockFieldAsync(fieldId, cancellationToken);
        }

        var match = (await db.Matches.FromSql($"SELECT *, xmin FROM matches.matches WHERE id = {matchId} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (match is null)
        {
            return MatchesErrors.MatchNotFound;
        }

        var lobby = new Lobby(match, await db.Seats.Where(s => s.MatchId == matchId).ToListAsync(cancellationToken));
        var result = await change(lobby);
        if (result.IsFailure)
        {
            return result;
        }

        if (db.ChangeTracker.HasChanges())
        {
            match.Version++;
        }

        await outbox.PublishSeatsAsync(match);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
        {
            return MatchesErrors.RequestIdReused;   // at the same moment, for another match
        }

        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
        return result;
    }

    /// <summary>
    /// A player who is on the field keeps the place. Inside <see cref="ChangeAsync"/>, with the player locked.
    /// </summary>
    public async Task<bool> HasEnteredAsync(Lobby lobby, Guid playerId, CancellationToken cancellationToken) =>
        lobby.Find(playerId) is not null && await access.HasEnteredAsync(lobby.Match.Id, playerId, cancellationToken);

    /// <summary>
    /// S4 by a decision of this module: the players see it at once, the event frees the slot. Inside <see cref="ChangeAsync"/> with the lock
    /// of the field. False when the owner or an admin was first: their event is on its way and cancels the match.
    /// </summary>
    public async Task<bool> TryCancelAsync(Lobby lobby, CancelReason reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await bookings.IsCancelledAsync(lobby.Match.BookingId, cancellationToken))
        {
            return false;
        }

        // Players waited for a match that was full late, and it failed because of those who left. Any other end is free.
        if (reason == CancelReason.NotGathered && lobby.Match.WasFullLate && lobby.LateLeavers is { Count: > 0 } late)
        {
            await outbox.PublishAsync(new MatchResultFinalizedV1(
                Guid.NewGuid(), now, lobby.Match.Version + 1, lobby.Match.Id, lobby.Match.BookingId, reason.ToString(),
                ScoreA: null, ScoreB: null, SideA: [], SideB: [], late, NoShows: []));
        }

        lobby.Cancel(reason, now);
        await outbox.PublishAsync(new MatchCancelledV1(
            Guid.NewGuid(), now, lobby.Match.Version + 1, lobby.Match.Id, lobby.Match.BookingId, reason.ToString()));
        return true;
    }
}
