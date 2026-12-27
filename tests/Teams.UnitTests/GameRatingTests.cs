using Shouldly;
using Teams.Domain;

namespace Teams.UnitTests;

public sealed class GameRatingTests
{
    private static readonly DateTimeOffset Now = new(2041, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly TeamsOptions _options = new();
    private readonly List<RatingChange> _log = [];

    private Team NewTeam(int rating, int ratedMatches)
    {
        var team = Team.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new TeamDetails("T", "Yasamal", "5x5", JoinPolicy.Everyone), rating, Now).Team;
        for (var i = 0; i < ratedMatches; i++)
        {
            team.ApplyMatch(Guid.NewGuid(), MatchResult.Draw, 0, 24, Now);
        }

        return team;
    }

    private string Apply(Team a, Team b, Guid game, int resultNo, int? scoreA, int? scoreB)
    {
        var lines = GameRating.Apply(a, b, [.. _log.Where(l => l.MatchId == game)], new GameOutcome(game, resultNo, scoreA, scoreB), _options, Now);
        _log.AddRange(lines);
        return string.Join(", ", lines.Select(l => $"{l.Kind} {l.Delta}"));
    }

    [Fact]
    public void Equal_teams_should_share_the_points_of_their_k()
    {
        var (a, b) = (NewTeam(1500, 5), NewTeam(1500, 4));

        Apply(a, b, Guid.NewGuid(), 1, 2, 1).ShouldBe("Match 12, Match -24");

        (a.Rating, b.Rating, a.RatedMatches, b.RatedMatches).ShouldBe((1512, 1476, 6, 5));
    }

    [Fact]
    public void A_surprise_should_be_worth_more()
    {
        Apply(NewTeam(1700, 5), NewTeam(1500, 5), Guid.NewGuid(), 1, 1, 0).ShouldBe("Match 6, Match -6");
        Apply(NewTeam(1700, 5), NewTeam(1500, 5), Guid.NewGuid(), 1, 0, 1).ShouldBe("Match -18, Match 18");
        Apply(NewTeam(1700, 5), NewTeam(1500, 5), Guid.NewGuid(), 1, 1, 1).ShouldBe("Match -6, Match 6");
    }

    [Fact]
    public void A_correction_should_leave_what_the_right_score_would_have_given()
    {
        var (a, b, c, game) = (NewTeam(1600, 9), NewTeam(1500, 9), NewTeam(1400, 9), Guid.NewGuid());
        var (rightA, rightB, rightC) = (NewTeam(1600, 9), NewTeam(1500, 9), NewTeam(1400, 9));
        Apply(rightA, rightB, Guid.NewGuid(), 1, 0, 2);

        Apply(a, b, game, 1, 2, 0);
        Apply(a, c, Guid.NewGuid(), 1, 1, 0);   // a later game stays as it was
        var later = a.Rating - 1600 - _log.First(l => l.TeamId == a.Id && l.MatchId == game).Delta;
        Apply(a, b, game, 2, 0, 2).ShouldStartWith("Correction -");

        (a.Rating, b.Rating, c.RatedMatches).ShouldBe((rightA.Rating + later, rightB.Rating, rightC.RatedMatches + 1));
        (a.RatedMatches, b.RatedMatches).ShouldBe((11, 10));
        Apply(a, b, game, 3, 5, 2);
        Apply(a, b, game, 4, 0, 2);
        (a.Rating, b.Rating).ShouldBe((rightA.Rating + later, rightB.Rating));
    }

    [Fact]
    public void A_removed_or_technical_result_should_take_everything_back()
    {
        var (a, b, game) = (NewTeam(1600, 4), NewTeam(1500, 9), Guid.NewGuid());
        Apply(a, b, game, 1, 2, 0);
        a.IsNew(5).ShouldBeFalse();

        Apply(a, b, game, 2, null, null);

        (a.Rating, b.Rating, a.RatedMatches, b.RatedMatches).ShouldBe((1600, 1500, 4, 9));
        Apply(a, b, game, 3, 2, 0);
        _log.Where(l => l.TeamId == a.Id).Select(l => $"{l.Kind} {l.KFactor}").ShouldBe(["Match 48", "Correction ", "Correction 48"]);
        a.Rating.ShouldBe(1600 + _log[0].Delta);
    }

    [Fact]
    public void Any_order_and_any_repeat_should_end_with_the_last_result()
    {
        (int No, int? A, int? B)[] results = [(1, 3, 0), (2, 1, 1), (3, null, null), (4, 0, 1)];
        var random = new Random(7);
        for (var i = 0; i < 100; i++)
        {
            _log.Clear();
            var (a, b, game) = (NewTeam(1600, 5), NewTeam(1500, 5), Guid.NewGuid());
            var events = results.Concat(results).ToArray();
            random.Shuffle(events);
            foreach (var (no, scoreA, scoreB) in events)
            {
                Apply(a, b, game, no, scoreA, scoreB);
            }

            (a.Rating, b.Rating, a.RatedMatches, b.RatedMatches).ShouldBe((1585, 1515, 6, 6));
        }
    }

    [Fact]
    public void Another_opponent_in_the_same_game_should_be_counted_afresh()
    {
        var (a, b, c, game) = (NewTeam(1600, 9), NewTeam(1500, 9), NewTeam(1900, 9), Guid.NewGuid());
        Apply(a, b, game, 1, 1, 0);
        Apply(a, b, game, 2, null, null);   // the game before it was corrected: now c is here

        Apply(c, b, game, 3, 0, 1);

        (a.Rating, a.RatedMatches).ShouldBe((1600, 9));
        (b.Rating, c.Rating).ShouldBe((1522, 1878));
    }
}
