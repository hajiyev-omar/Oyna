using Matches.Data;
using Matches.Domain;
using SharedKernel;

namespace Matches.Timers;

/// <summary>
/// The three timers of a result, each a minute after the moment the players see. The rules are in
/// <see cref="ResultSheet.Pass"/>; a timer whose moment has gone by for another reason changes nothing.
/// </summary>
internal sealed class ResultTimers(ResultStore store, TimeProvider clock)
{
    public Task RunAsync(Guid matchId, ResultDeadline deadline, CancellationToken cancellationToken) =>
        store.ChangeAsync(matchId, sheet =>
        {
            sheet.Pass(deadline, clock.GetUtcNow());
            return Result.Success();
        }, cancellationToken);
}
