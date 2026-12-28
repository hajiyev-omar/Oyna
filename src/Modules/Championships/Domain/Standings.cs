namespace Championships.Domain;

/// <param name="TeamId">The application.</param>
internal sealed record StandingsRow(Guid TeamId, int Played, int Wins, int Draws, int Losses, int GoalsFor, int GoalsAgainst)
{
    public int Points => (3 * Wins) + Draws;

    public int GoalDifference => GoalsFor - GoalsAgainst;
}

/// <summary>The table of a group or a league. Never stored: always counted from the results.</summary>
internal static class Standings
{
    /// <summary>Points, goal difference, goals scored, and at last the order of the draw: never a lot.</summary>
    /// <param name="teams">In the order of the draw.</param>
    /// <param name="games">Of this group.</param>
    public static IReadOnlyList<StandingsRow> Of(IEnumerable<Guid> teams, IReadOnlyCollection<Game> games) =>
    [
        .. teams.Select(t => RowOf(t, games))
            .OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalDifference).ThenByDescending(r => r.GoalsFor),
    ];

    private static StandingsRow RowOf(Guid team, IEnumerable<Game> games)
    {
        var (played, wins, draws, scored, conceded) = (0, 0, 0, 0, 0);
        foreach (var game in games.Where(g => g.Result is not null && g.Has(team)))
        {
            var side = game.ApplicationA == team ? Side.A : Side.B;
            var (own, other) = side == Side.A ? (game.Result!.ScoreA, game.Result.ScoreB) : (game.Result!.ScoreB, game.Result.ScoreA);
            played++;
            wins += own > other ? 1 : 0;
            draws += own == other ? 1 : 0;
            scored += own;
            conceded += other;
        }

        return new StandingsRow(team, played, wins, draws, played - wins - draws, scored, conceded);
    }
}
