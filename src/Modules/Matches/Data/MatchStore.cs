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
internal sealed class MatchStore(MatchesDbContext db, IDbContextOutbox<MatchesDbContext> outbox)
{
    /// <summary>Saves and commits what <paramref name="change"/> did, unless it returned an error.</summary>
    /// <param name="playerId">
    /// The player who may get a place. Locked before the match, because the limit covers all matches of the player.
    /// </param>
    public async Task<Result> ChangeAsync(
        Guid matchId, Guid? playerId, Func<Lobby, Task<Result>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (playerId is { } player)
        {
            await db.Database.LockPlayerAsync(player, cancellationToken);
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

    /// <summary>S4 by a decision of this module: the players see it at once, the event frees the slot. Inside <see cref="ChangeAsync"/>.</summary>
    public async Task CancelAsync(Lobby lobby, CancelReason reason, DateTimeOffset now)
    {
        lobby.Cancel(reason, now);
        await outbox.PublishAsync(new MatchCancelledV1(
            Guid.NewGuid(), now, lobby.Match.Version + 1, lobby.Match.Id, lobby.Match.BookingId, reason.ToString()));
    }
}
