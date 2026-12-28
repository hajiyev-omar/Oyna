using Championships.Domain;
using Shouldly;

namespace Championships.UnitTests;

public sealed class GroupPlanTests
{
    /// <summary>Team 1 is the strongest.</summary>
    private static RatedTeam[] Teams(int count) =>
        [.. Enumerable.Range(1, count).Select(i => new RatedTeam(IdOf(i), 2000 - (i * 10)))];

    private static Guid IdOf(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static string Groups(PlaySystem system, int places, IReadOnlyCollection<RatedTeam> teams) =>
        string.Join(" | ", GroupPlan.Deal(system, places, teams).Value
            .GroupBy(t => t.GroupNo).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}: {string.Join(' ', g.OrderBy(t => t.Order).Select(t => int.Parse(t.Id.ToString()[24..])))}"));

    [Fact]
    public void Sixteen_teams_should_be_dealt_as_a_snake() =>
        Groups(PlaySystem.GroupsPlayOff, 16, Teams(16)).ShouldBe("1: 1 8 9 16 | 2: 2 7 10 15 | 3: 3 6 11 14 | 4: 4 5 12 13");

    [Theory]
    [InlineData(16, 14, "4 4 3 3")]
    [InlineData(16, 12, "3 3 3 3")]
    [InlineData(16, 11, "6 5")]
    [InlineData(16, 6, "3 3")]
    [InlineData(8, 8, "4 4")]
    [InlineData(8, 7, "4 3")]
    [InlineData(32, 32, "4 4 4 4 4 4 4 4")]
    [InlineData(32, 23, "6 6 6 5")]
    [InlineData(32, 24, "3 3 3 3 3 3 3 3")]
    public void Every_group_should_have_three_teams_at_least(int places, int teams, string sizes) =>
        string.Join(' ', GroupPlan.Deal(PlaySystem.GroupsPlayOff, places, Teams(teams)).Value
                .GroupBy(t => t.GroupNo).Select(g => g.Count()).OrderDescending())
            .ShouldBe(sizes);

    [Fact]
    public void Any_order_of_the_input_should_give_the_same_groups()
    {
        var random = new Random(7);
        // Half of them are new and count the same: only the id is left.
        RatedTeam[] teams = [.. Teams(14).Select((t, i) => i % 2 == 0 ? t with { Rating = 1200 } : t)];
        var expected = GroupPlan.Deal(PlaySystem.GroupsPlayOff, 16, teams).Value;

        for (var i = 0; i < 50; i++)
        {
            random.Shuffle(teams);
            GroupPlan.Deal(PlaySystem.GroupsPlayOff, 16, teams).Value.ShouldBe(expected);
        }
    }

    [Fact]
    public void Other_systems_should_have_one_table_or_only_an_order()
    {
        Groups(PlaySystem.League, 8, Teams(5)).ShouldBe("1: 1 2 3 4 5");
        Groups(PlaySystem.PlayOff, 8, Teams(5)).ShouldBe(": 1 2 3 4 5");
    }

    [Theory]
    [InlineData("GroupsPlayOff", 6)]
    [InlineData("PlayOff", 4)]
    [InlineData("League", 3)]
    public void Too_few_teams_should_be_refused(string name, int needed)
    {
        var system = Enum.Parse<PlaySystem>(name);
        GroupPlan.Deal(system, 16, Teams(needed)).IsSuccess.ShouldBeTrue();
        GroupPlan.Deal(system, 16, Teams(needed - 1)).Error.Code.ShouldBe("Championships.NotEnoughTeams");
    }
}
