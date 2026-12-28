using Championships.Data.Configurations;
using Championships.Domain;
using Common.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Championships.Data;

/// <summary>
/// Every change of a championship and its applications goes through the lock of its row, one after another: two approvals for the last
/// place, one player in two squads, an application against the end of the registration. The unique indexes stay as the guarantee.
/// </summary>
internal sealed class ChampionshipStore(
    ChampionshipsDbContext db, IDbContextOutbox<ChampionshipsDbContext> outbox, TimeProvider clock)
{
    /// <summary>Saves and commits what <paramref name="change"/> did, unless it returned an error, and sets the next timer.</summary>
    public async Task<Result> ChangeAsync(
        Guid id, Func<Championship, DateTimeOffset, Task<Result>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var championship = (await db.Championships
            .FromSql($"SELECT *, xmin FROM championships.championships WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (championship is null)
        {
            return ChampionshipsErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var planned = championship.NextStepAt;
        championship.Advance(now);
        var result = await change(championship, now);
        if (result.IsFailure)
        {
            return result;
        }

        championship.Advance(now);
        if (championship.NextStepAt is { } next && next != planned)
        {
            // The timer of the old date stays where it is and will find nothing to do.
            await outbox.ScheduleAsync(new ChampionshipsModule.DateReached(id), next + Championship.TimerDelay);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
        {
            return ChampionshipsErrors.RequestIdReused;   // at the same moment, for another championship
        }
        catch (DbUpdateException ex) when (ex.IsExclusionViolation(TeamTimeConfiguration.NoOverlap))
        {
            return ChampionshipsErrors.TeamBusy([]);   // GameStore looks first; this is the last line of defence
        }

        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
        return result;
    }

    /// <summary>The line for the log, saved with the change.</summary>
    public void Log(
        Guid adminId, AdminActionType action, Guid championshipId, DateTimeOffset now,
        Guid? applicationId = null, string? reason = null, string? details = null, Guid? gameId = null) =>
        db.AdminActions.Add(new AdminAction
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = action,
            ChampionshipId = championshipId,
            ApplicationId = applicationId,
            GameId = gameId,
            Reason = reason,
            Details = details,
            At = now,
        });
}
