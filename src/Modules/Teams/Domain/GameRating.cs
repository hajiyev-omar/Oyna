namespace Teams.Domain;

/// <param name="ResultNo">Grows with every change of the result.</param>
/// <param name="ScoreA">Null like <paramref name="ScoreB"/> when the game does not count.</param>
internal sealed record GameOutcome(Guid GameId, int ResultNo, int? ScoreA, int? ScoreB);

/// <summary>
/// What a game of a championship does to the ratings of its two teams. A result can be corrected, so a line is the difference to what the
/// game has changed so far, always counted from the ratings and the K before the game. Later games stay as they were.
/// </summary>
internal static class GameRating
{
    private const double Scale = 400;

    /// <param name="log">All lines of this game.</param>
    /// <returns>The new lines. None for a team that has seen this result or a later one.</returns>
    public static IReadOnlyList<RatingChange> Apply(
        Team a, Team b, IReadOnlyCollection<RatingChange> log, GameOutcome game, TeamsOptions options, DateTimeOffset now)
    {
        var (logA, logB) = (LinesOf(a), LinesOf(b));
        var (beforeA, beforeB) = (a.Rating - logA.Sum(l => l.Delta), b.Rating - logB.Sum(l => l.Delta));
        MatchResult? resultA = game is { ScoreA: { } own, ScoreB: { } other } ? ResultOf(own, other) : null;
        MatchResult? resultB = resultA is null ? null : ResultOf(game.ScoreB!.Value, game.ScoreA!.Value);
        return [.. new[] { ApplyTo(a, logA, beforeA, b.Id, beforeB, resultA), ApplyTo(b, logB, beforeB, a.Id, beforeA, resultB) }.OfType<RatingChange>()];

        List<RatingChange> LinesOf(Team team) => [.. log.Where(l => l.TeamId == team.Id).OrderBy(l => l.ResultNo)];

        RatingChange? ApplyTo(Team team, List<RatingChange> lines, int before, Guid opponentId, int opponentBefore, MatchResult? result)
        {
            if (lines.Count > 0 && lines[^1].ResultNo >= game.ResultNo)
            {
                return null;
            }

            var wasCounted = lines.Count > 0 && lines[^1].Result is not null;
            GameSnapshot? snapshot = null;
            if (result is not null)
            {
                // The first score of these two teams decides, however late the correction is.
                snapshot = lines.Find(l => l.OpponentId == opponentId)?.Snapshot ?? new GameSnapshot(
                    before, opponentId, opponentBefore, options.KFactor(team.RatedMatches - (wasCounted ? 1 : 0)));
            }

            var target = snapshot is null ? 0 : Change(snapshot, result!.Value);
            return team.ApplyGame(
                game, result, target - lines.Sum(l => l.Delta), snapshot,
                isFirst: lines.TrueForAll(l => l.Kind != RatingChangeKind.Match), wasCounted, now);
        }
    }

    internal static int Change(GameSnapshot before, MatchResult result)
    {
        var expected = 1 / (1 + Math.Pow(10, (before.OpponentRating - before.Rating) / Scale));
        var points = result switch
        {
            MatchResult.Win => 1,
            MatchResult.Draw => 0.5,
            _ => 0,
        };
        return (int)Math.Round(before.KFactor * (points - expected), MidpointRounding.AwayFromZero);
    }

    private static MatchResult ResultOf(int own, int other) =>
        own > other ? MatchResult.Win : own == other ? MatchResult.Draw : MatchResult.Loss;
}
