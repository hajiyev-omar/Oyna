using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Domain;

namespace Teams.Data;

/// <summary>
/// Every change of a team goes through the lock of its row, one after another: two joins for the last place, a leave
/// against a handover, a request against an invitation. The unique indexes stay as the guarantee.
/// </summary>
internal static class RosterStore
{
    /// <summary>Saves and commits what <paramref name="change"/> did, unless it returned an error.</summary>
    public static async Task<Result> ChangeAsync(
        TeamsDbContext db, Guid teamId, Func<Roster, Task<Result>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var team = (await db.Teams.FromSql($"SELECT *, xmin FROM teams.teams WHERE id = {teamId} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (team is null)
        {
            return TeamsErrors.TeamNotFound;
        }

        var members = await db.Members.Where(m => m.TeamId == teamId).ToListAsync(cancellationToken);
        var result = await change(new Roster(team, members));
        if (result.IsFailure)
        {
            return result;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public static async Task<OpenJoin?> OpenJoinAsync(
        this TeamsDbContext db, Guid teamId, Guid playerId, CancellationToken cancellationToken) =>
        await db.OpenJoins.SingleOrDefaultAsync(j => j.TeamId == teamId && j.PlayerId == playerId, cancellationToken);

    /// <summary>The player takes a place and the request or invitation is over.</summary>
    public static Result Admit(this TeamsDbContext db, Roster roster, Guid playerId, OpenJoin? open, DateTimeOffset now)
    {
        var added = roster.Add(playerId, now);
        if (added.IsFailure)
        {
            return added;
        }

        db.Members.Add(added.Value);
        if (open is not null)
        {
            db.OpenJoins.Remove(open);
        }

        return Result.Success();
    }
}
