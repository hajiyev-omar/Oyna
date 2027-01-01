using Common.Data;
using Identity.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel;

namespace Matches.Consumers;

/// <summary>
/// S5: a blocked player gives up the places, requests and invitations of matches that start before the block ends. Who is on
/// the field already stays. Every match is a change of its own, and a repeat finds nothing to do.
/// </summary>
internal sealed class UserBlockedConsumer(
    MatchesDbContext db, MatchStore store, IIdentityQueries identity, IServiceScopeFactory scopes, TimeProvider clock)
{
    public async Task HandleAsync(UserBlockedV1 message, CancellationToken cancellationToken)
    {
        if (!message.RemoveFromMatches)
        {
            return;
        }

        var (playerId, now) = (message.UserId, clock.GetUtcNow());
        // Under the lock: a join that did not see the block yet is saved by now, and the next one sees it.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.LockPlayerAsync(playerId, cancellationToken);
        var matchIds = await db.Matches.AsNoTracking()
            .Where(m => m.Status == MatchStatus.Active && m.StartsAt > now
                && (message.BlockedUntil == null || m.StartsAt < message.BlockedUntil)
                && (db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == playerId && s.Status == SeatStatus.Taken)
                    || db.OpenJoins.Any(j => j.MatchId == m.Id && j.PlayerId == playerId)))
            .OrderBy(m => m.StartsAt)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        foreach (var matchId in matchIds)
        {
            // An outbox sends its messages once, so every match needs a scope of its own.
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<UserBlockedConsumer>().FreeAsync(matchId, playerId, cancellationToken);
        }
    }

    private Task FreeAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        store.ChangeAsync(matchId, playerId, async lobby =>
        {
            // An admin may have ended the block before this message arrived.
            var now = clock.GetUtcNow();
            if (lobby.CheckOpen(now) is not null
                || (await identity.FindBlockedAtAsync([playerId], lobby.Match.StartsAt, cancellationToken)).Count == 0)
            {
                return Result.Success();
            }

            if (await db.OpenJoinAsync(matchId, playerId, cancellationToken) is { } open)
            {
                db.OpenJoins.Remove(open);
            }

            if (!await store.HasEnteredAsync(lobby, playerId, cancellationToken) && !lobby.Block(playerId, now))
            {
                await store.TryCancelAsync(lobby, CancelReason.ByAdmin, now, cancellationToken);
            }

            return Result.Success();
        }, cancellationToken, mayCancel: true);
}
