using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;

namespace Players.Consumers;

/// <summary>
/// The only place that changes a rating after the start. All lines of a match are saved together, so a repeated event finds
/// them and stops; the unique key (player, match) is the guarantee.
/// </summary>
internal sealed class MatchResultConsumer(PlayersDbContext db, IOptions<PlayersOptions> options, TimeProvider clock)
{
    private const string Qr = "Qr";

    public async Task HandleAsync(MatchResultFinalizedV1 message, CancellationToken cancellationToken)
    {
        var entered = message.SideA.Concat(message.SideB).Where(p => p.EnteredBy is not null).ToList();
        Guid[] ids = [.. entered.Select(p => p.PlayerId).Concat(message.LateLeavers).Concat(message.NoShows).Distinct()];

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // By id, so that two matches with the same players wait for each other instead of blocking each other.
        var players = await db.Players
            .FromSql($"SELECT *, xmin FROM players.players WHERE id = ANY ({ids}) ORDER BY id FOR UPDATE")
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        if (await db.RatingChanges.AnyAsync(
                c => c.MatchId == message.MatchId && ids.Contains(c.PlayerId), cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (message is { ScoreA: { } scoreA, ScoreB: { } scoreB })
        {
            foreach (var (player, delta) in Elo.Changes(Side(message.SideA), Side(message.SideB), scoreA, scoreB, options.Value))
            {
                db.RatingChanges.Add(player.ApplyMatch(message.MatchId, delta, options.Value, now));
            }
        }

        Punish(message.LateLeavers, RatingChangeKind.LateLeave);
        Punish(message.NoShows, RatingChangeKind.NoShow);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        List<Participant> Side(IEnumerable<ResultPlayer> side) =>
            [.. side.Where(p => p.EnteredBy is not null).Select(p => new Participant(players[p.PlayerId], p.EnteredBy == Qr))];

        void Punish(IEnumerable<Guid> playerIds, RatingChangeKind kind) =>
            db.RatingChanges.AddRange(playerIds.Select(id => players[id].ApplyPenalty(message.MatchId, kind, options.Value, now)));
    }
}
