using Matches.Domain;
using Shouldly;

namespace Matches.UnitTests;

public sealed class SplitPlannerTests
{
    [Theory]
    [InlineData(2, 0)]
    [InlineData(8, 3)]
    [InlineData(9, 2)]
    [InlineData(10, 0)]
    [InlineData(10, 10)]
    [InlineData(22, 5)]
    public void Everybody_should_be_on_one_side_with_the_captain_on_a_and_new_players_dealt_out(int count, int newOnes)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var random = new Random(seed);
            var players = Enumerable.Range(0, count)
                .Select(i => new SplitPlayer(Guid.NewGuid(), i < newOnes ? null : random.Next(900, 1900))).ToList();
            var captain = players[random.Next(count)].Id;

            var sides = SplitPlanner.Suggest(players, captain, random);

            sides.A.Concat(sides.B).ShouldBe(players.Select(p => p.Id), ignoreOrder: true);
            sides.A.ShouldContain(captain);
            Math.Abs(sides.A.Count - sides.B.Count).ShouldBeLessThanOrEqualTo(1);
            var isNew = players.Where(p => p.Rating is null).Select(p => p.Id).ToHashSet();
            Math.Abs(sides.A.Count(isNew.Contains) - sides.B.Count(isNew.Contains)).ShouldBeLessThanOrEqualTo(1);
        }
    }

    [Fact]
    public void The_players_of_the_screen_should_be_as_even_as_on_it()
    {
        int[] ratings = [1540, 1610, 1410, 1430, 1350, 1505, 1480, 1470, 1390, 1355];
        var players = ratings.Select(r => new SplitPlayer(Guid.NewGuid(), r)).ToList();
        var ratingOf = players.ToDictionary(p => p.Id, p => p.Rating!.Value);

        for (var seed = 0; seed < 100; seed++)
        {
            var sides = SplitPlanner.Suggest(players, players[0].Id, new Random(seed));

            Math.Abs(sides.A.Average(id => ratingOf[id]) - sides.B.Average(id => ratingOf[id])).ShouldBeLessThanOrEqualTo(28);
        }
    }

    [Fact]
    public void Another_try_should_show_other_sides()
    {
        var random = new Random(7);
        var players = Enumerable.Range(0, 10).Select(i => new SplitPlayer(Guid.NewGuid(), 1300 + 30 * i)).ToList();

        var tries = Enumerable.Range(0, 10)
            .Select(_ => string.Join(',', SplitPlanner.Suggest(players, players[0].Id, random).A.Order()))
            .Distinct();

        tries.Count().ShouldBeGreaterThan(1);
    }
}
