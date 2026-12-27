using Championships.Domain;
using Shouldly;

namespace Championships.UnitTests;

public sealed class GamePlanTests
{
    private static Guid IdOf(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static int NumberOf(Guid id) => int.Parse(id.ToString()[24..]);

    /// <summary>Team 1 is the strongest.</summary>
    private static IReadOnlyList<DrawnTeam> Draw(PlaySystem system, int places, int teams) => GroupPlan.Deal(
        system, places, [.. Enumerable.Range(1, teams).Select(i => new RatedTeam(IdOf(i), 2000 - (i * 10)))]).Value;

    private static IReadOnlyList<PlannedGame> Plan(PlaySystem system, int places, int teams) =>
        GamePlan.Create(system, Draw(system, places, teams));

    private static string Text(PlannedGame game) => $"{game.Number}: {Text(game.A)}-{Text(game.B)}";

    private static string Text(Entrant entrant) => entrant.TeamId is { } id ? NumberOf(id).ToString() : entrant.From!;

    [Fact]
    public void Everybody_should_meet_everybody_once_and_play_once_in_a_round()
    {
        for (var teams = 3; teams <= 20; teams++)
        {
            var games = Plan(PlaySystem.League, 32, teams);

            games.Count.ShouldBe(teams * (teams - 1) / 2);
            games.Select(g => g.A.TeamId!.Value.CompareTo(g.B.TeamId!.Value) < 0 ? (g.A.TeamId, g.B.TeamId) : (g.B.TeamId, g.A.TeamId))
                .Distinct().Count().ShouldBe(games.Count);
            foreach (var round in games.GroupBy(g => g.Round))
            {
                round.SelectMany(g => new[] { g.A.TeamId, g.B.TeamId }).ShouldBeUnique();
            }

            games.Max(g => g.Round).ShouldBe(teams % 2 == 0 ? teams - 1 : teams);
        }
    }

    [Fact]
    public void Two_groups_should_give_semi_finals_across()
    {
        var games = Plan(PlaySystem.GroupsPlayOff, 8, 8);

        games.Take(4).Select(Text).ShouldBe(["1: 1-8", "2: 4-5", "3: 2-7", "4: 3-6"]);
        games.Take(4).Select(g => g.GroupNo).ShouldBe([1, 1, 2, 2]);
        games.Skip(12).Select(g => $"{g.Stage} {Text(g)}").ShouldBe(
            ["SemiFinal 13: A1-B2", "SemiFinal 14: B1-A2", "ThirdPlace 15: L13-L14", "Final 16: W13-W14"]);
    }

    [Fact]
    public void Teams_of_a_group_should_be_in_different_halves()
    {
        Plan(PlaySystem.GroupsPlayOff, 16, 16).Skip(24).Select(Text).ShouldBe(
            ["25: A1-B2", "26: C1-D2", "27: B1-A2", "28: D1-C2", "29: W25-W26", "30: W27-W28", "31: L29-L30", "32: W29-W30"]);
        Plan(PlaySystem.GroupsPlayOff, 32, 32).Where(g => g.Stage == Stage.RoundOf16).Select(g => $"{Text(g.A)}-{Text(g.B)}").ShouldBe(
            ["A1-B2", "C1-D2", "E1-F2", "G1-H2", "B1-A2", "D1-C2", "F1-E2", "H1-G2"]);
    }

    [Fact]
    public void A_play_off_should_let_the_strongest_wait_for_the_second_round()
    {
        Plan(PlaySystem.PlayOff, 8, 8).Select(Text).ShouldBe(
            ["1: 1-8", "2: 4-5", "3: 2-7", "4: 3-6", "5: W1-W2", "6: W3-W4", "7: L5-L6", "8: W5-W6"]);
        Plan(PlaySystem.PlayOff, 8, 5).Select(Text).ShouldBe(["1: 4-5", "2: 1-W1", "3: 2-3", "4: L2-L3", "5: W2-W3"]);
        Plan(PlaySystem.PlayOff, 4, 4).Select(g => g.Stage).ShouldBe([Stage.SemiFinal, Stage.SemiFinal, Stage.ThirdPlace, Stage.Final]);
    }

    [Fact]
    public void Every_size_of_a_play_off_should_have_no_empty_game()
    {
        for (var teams = 4; teams <= 32; teams++)
        {
            var games = Plan(PlaySystem.PlayOff, 32, teams);

            games.Count.ShouldBe(teams);   // one loser in every game, and the one for the third place
            games.Select(g => g.Number).ShouldBe(Enumerable.Range(1, teams));
            games.SelectMany(g => new[] { g.A.TeamId, g.B.TeamId }).OfType<Guid>().Select(NumberOf).Order()
                .ShouldBe(Enumerable.Range(1, teams));
            games.SelectMany(g => new[] { g.A.From, g.B.From }).OfType<string>().ShouldBeUnique();
            foreach (var game in games)
            {
                new[] { game.A.From, game.B.From }.OfType<string>().ShouldAllBe(f => int.Parse(f.Substring(1)) < game.Number);
            }

            games[^2].Stage.ShouldBe(Stage.ThirdPlace);
            games[^1].Stage.ShouldBe(Stage.Final);
        }
    }

    [Fact]
    public void Any_order_of_the_input_should_give_the_same_games()
    {
        var random = new Random(7);
        var teams = Draw(PlaySystem.GroupsPlayOff, 16, 14).ToArray();
        var expected = GamePlan.Create(PlaySystem.GroupsPlayOff, teams);

        for (var i = 0; i < 30; i++)
        {
            random.Shuffle(teams);
            GamePlan.Create(PlaySystem.GroupsPlayOff, teams).ShouldBe(expected);
        }
    }
}
