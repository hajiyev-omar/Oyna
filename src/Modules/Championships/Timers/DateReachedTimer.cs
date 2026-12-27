using Championships.Data;
using SharedKernel;

namespace Championships.Timers;

/// <summary>
/// Timer <c>DateReached</c>: the registration ends or the first day begins. <c>ChangeAsync</c> does what is due by the dates the
/// championship has now, so a timer that was set for an earlier date changes nothing.
/// </summary>
internal sealed class DateReachedTimer(ChampionshipStore store)
{
    public Task RunAsync(Guid championshipId, CancellationToken cancellationToken) =>
        store.ChangeAsync(championshipId, (_, _) => Task.FromResult(Result.Success()), cancellationToken);
}
