using Matches.Data;
using Matches.Domain;
using SharedKernel;

namespace Matches.Timers;

/// <summary>
/// Timer <c>GatheringEnded</c>, scheduled by CreateMatch for <c>gather_deadline + 60 s</c>. The rule is
/// <see cref="Lobby.MissedGathering"/>; until this run players can still join.
/// </summary>
internal sealed class GatheringEndedTimer(MatchStore store, TimeProvider clock)
{
    public Task RunAsync(Guid matchId, CancellationToken cancellationToken) =>
        store.ChangeAsync(matchId, playerId: null, async lobby =>
        {
            var now = clock.GetUtcNow();
            if (lobby.MissedGathering(now))
            {
                await store.TryCancelAsync(lobby, CancelReason.NotGathered, now, cancellationToken);
            }

            return Result.Success();
        }, cancellationToken, mayCancel: true);
}
