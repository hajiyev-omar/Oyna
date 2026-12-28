namespace Players.Domain;

/// <param name="ByQr">Let in by the code of the ticket; an entry by hand does not change a rating.</param>
internal sealed record Participant(Player Player, bool ByQr);

/// <summary>
/// Rule F21. The rating of a side is the average of those who entered. A new player counts as the average visible rating of the
/// match: with the hidden one inside, everybody could count it back from the visible changes.
/// </summary>
internal static class Elo
{
    private const double Scale = 400;

    /// <summary>Whose rating changes, and by how much. Nobody's when the sides were not equal on the field.</summary>
    public static IReadOnlyList<(Player Player, int Delta)> Changes(
        IReadOnlyCollection<Participant> sideA, IReadOnlyCollection<Participant> sideB, int scoreA, int scoreB, PlayersOptions options)
    {
        if (sideA.Count != sideB.Count || sideA.Count == 0)
        {
            return [];
        }

        var usual = sideA.Concat(sideB).Average(p => p.Player.VisibleRating(options.NewMatches)) ?? options.DefaultRating;
        var expectedA = 1 / (1 + Math.Pow(10, (AverageOf(sideB) - AverageOf(sideA)) / Scale));
        var resultA = scoreA > scoreB ? 1 : scoreA == scoreB ? 0.5 : 0;
        return [.. ChangesOf(sideA, resultA - expectedA), .. ChangesOf(sideB, expectedA - resultA)];

        double AverageOf(IEnumerable<Participant> side) => side.Average(p => p.Player.VisibleRating(options.NewMatches) ?? usual);

        IEnumerable<(Player, int)> ChangesOf(IEnumerable<Participant> side, double surprise) =>
            side.Where(p => p.ByQr).Select(p => (p.Player,
                (int)Math.Round(options.KFactor(p.Player.IsNew(options.NewMatches)) * surprise, MidpointRounding.AwayFromZero)));
    }
}
