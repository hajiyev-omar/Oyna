using Championships.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Teams.Data;
using Teams.Domain;

namespace Teams.Consumers;

/// <summary>
/// The only place that changes the rating of a team after the start. Results of one game can come twice and in any order: the last
/// number wins, and the unique key (team, game, number) is the guarantee.
/// </summary>
internal sealed class GameResultConsumer(TeamsDbContext db, IOptions<TeamsOptions> options, TimeProvider clock)
{
    public async Task HandleAsync(GameResultChangedV1 message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // By id, so that two games with the same teams wait for each other instead of blocking each other.
        Guid[] ids = [message.TeamA, message.TeamB];
        var teams = await db.Teams
            .FromSql($"SELECT *, xmin FROM teams.teams WHERE id = ANY ({ids}) ORDER BY id FOR UPDATE")
            .ToDictionaryAsync(t => t.Id, cancellationToken);
        var log = await db.RatingChanges.AsNoTracking()
            .Where(c => c.MatchId == message.GameId && ids.Contains(c.TeamId)).ToListAsync(cancellationToken);

        db.RatingChanges.AddRange(GameRating.Apply(
            teams[message.TeamA],
            teams[message.TeamB],
            log,
            new GameOutcome(message.GameId, (int)message.Version, message.ScoreA, message.ScoreB),
            options.Value,
            clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
