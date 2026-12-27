using System.Globalization;

namespace Championships.Domain;

/// <param name="TeamId">Null while it is not known.</param>
/// <param name="From">See <see cref="Game.FromA"/>.</param>
internal sealed record Entrant(Guid? TeamId, string? From);

internal sealed record PlannedGame(int Number, Stage Stage, int? GroupNo, int? Round, Entrant A, Entrant B);

/// <summary>
/// All games of a championship from the order of its teams and their groups: no chance and no clock, so the same groups always give
/// the same games.
/// </summary>
internal static class GamePlan
{
    /// <summary>How many of a group go on.</summary>
    private const int GoOn = 2;

    public static string GroupName(int groupNo) => ((char)('A' + groupNo - 1)).ToString();

    /// <param name="teams">From <see cref="GroupPlan"/>, in any order.</param>
    public static IReadOnlyList<PlannedGame> Create(PlaySystem system, IReadOnlyCollection<DrawnTeam> teams)
    {
        var games = new List<PlannedGame>();
        var ordered = teams.OrderBy(t => t.Order).ToList();
        if (system != PlaySystem.PlayOff)
        {
            AddGroups(games, ordered);
        }

        if (system != PlaySystem.League)
        {
            AddPlayOff(games, system == PlaySystem.PlayOff ? BySeed(ordered) : ByGroups(ordered.Max(t => t.GroupNo!.Value)));
        }

        return games;
    }

    /// <summary>The first round of every group, then the second one, and so on.</summary>
    private static void AddGroups(List<PlannedGame> games, List<DrawnTeam> ordered)
    {
        var groups = ordered.GroupBy(t => t.GroupNo!.Value).OrderBy(g => g.Key)
            .Select(g => (No: g.Key, Rounds: RoundRobin([.. g.Select(t => t.Id)]))).ToList();
        for (var round = 0; round < groups.Max(g => g.Rounds.Count); round++)
        {
            foreach (var (no, rounds) in groups.Where(g => round < g.Rounds.Count))
            {
                foreach (var (a, b) in rounds[round])
                {
                    games.Add(new PlannedGame(games.Count + 1, Stage.Group, no, round + 1, new Entrant(a, null), new Entrant(b, null)));
                }
            }
        }
    }

    /// <summary>The circle method: the first stays, the others go around. With an odd number one rests in every round.</summary>
    private static List<List<(Guid A, Guid B)>> RoundRobin(List<Guid?> teams)
    {
        if (teams.Count % 2 != 0)
        {
            teams.Add(null);
        }

        var rounds = new List<List<(Guid, Guid)>>();
        for (var round = 0; round < teams.Count - 1; round++)
        {
            var games = new List<(Guid, Guid)>();
            for (var i = 0; i < teams.Count / 2; i++)
            {
                if (teams[i] is { } a && teams[^(i + 1)] is { } b)
                {
                    games.Add((a, b));
                }
            }

            rounds.Add(games);
            teams.Insert(1, teams[^1]);
            teams.RemoveAt(teams.Count - 1);
        }

        return rounds;
    }

    /// <summary>A1–B2, C1–D2 in one half, B1–A2, D1–C2 in the other: teams of a group meet again only at the very end.</summary>
    private static List<Entrant?> ByGroups(int groups)
    {
        int[] odd = [.. Enumerable.Range(1, groups).Where(g => g % 2 != 0)];
        return [.. odd.SelectMany(g => Pair(g, g + 1)), .. odd.SelectMany(g => Pair(g + 1, g))];

        static Entrant[] Pair(int first, int second) =>
            [new(null, $"{GroupName(first)}1"), new(null, $"{GroupName(second)}{GoOn}")];
    }

    /// <summary>
    /// 1–8, 4–5, 2–7, 3–6: the strongest two can meet only in the final. Null where there is no team: the opponent has no game in the
    /// first round.
    /// </summary>
    private static List<Entrant?> BySeed(List<DrawnTeam> ordered)
    {
        List<int> seeds = [1];
        while (seeds.Count < ordered.Count)
        {
            var sum = (seeds.Count * 2) + 1;
            seeds = [.. seeds.SelectMany(s => new[] { s, sum - s })];
        }

        return [.. seeds.Select(s => s <= ordered.Count ? new Entrant(ordered[s - 1].Id, null) : null)];
    }

    private static void AddPlayOff(List<PlannedGame> games, List<Entrant?> round)
    {
        while (round.Count > 1)
        {
            var stage = StageOf(round.Count);
            var next = new List<Entrant?>();
            var played = new List<int>();
            foreach (var pair in round.Chunk(2))
            {
                if (pair[1] is null)
                {
                    next.Add(pair[0]);
                    continue;
                }

                var number = games.Count + 1;
                games.Add(new PlannedGame(number, stage, null, null, pair[0]!, pair[1]!));
                next.Add(new Entrant(null, Text('W', number)));
                played.Add(number);
            }

            if (stage == Stage.SemiFinal)
            {
                // Before the final, which is the last game.
                games.Add(new PlannedGame(
                    games.Count + 1, Stage.ThirdPlace, null, null, new Entrant(null, Text('L', played[0])), new Entrant(null, Text('L', played[1]))));
            }

            round = next;
        }
    }

    private static string Text(char what, int number) => what + number.ToString(CultureInfo.InvariantCulture);

    private static Stage StageOf(int teams) => teams switch
    {
        2 => Stage.Final,
        4 => Stage.SemiFinal,
        8 => Stage.QuarterFinal,
        16 => Stage.RoundOf16,
        _ => Stage.RoundOf32,
    };
}
