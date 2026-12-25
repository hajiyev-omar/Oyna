using Matches.Domain;
using NetTopologySuite.Geometries;
using Settings.Contracts;
using Shouldly;

namespace Matches.UnitTests;

public sealed class LobbyTests
{
    private static readonly DateTimeOffset Start = new(2030, 6, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly PlatformSettings Platform = new(24, 2, 10, 60, 30, 24, 72, 3);

    /// <summary>Before the free time ends, a day before the start.</summary>
    private static readonly DateTimeOffset Early = Start.AddDays(-3);
    private static readonly DateTimeOffset Late = Start.AddHours(-5);
    private static readonly DateTimeOffset Deadline = Start.AddHours(-3);

    /// <summary>A 5x5 match, 10 places, with <paramref name="players"/> players who came at <paramref name="at"/>.</summary>
    private static Lobby LobbyOf(int players, DateTimeOffset at)
    {
        var field = new MatchField(
            Guid.NewGuid(), "1", "Arena", "Street", "Yasamal", new Point(49.8, 40.3) { SRID = 4326 }, "5x5", Indoor: true);
        var match = Match.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddHours(1), 6000, field,
            new Conditions(MatchAccess.Open, null, null, null), InviteCodes.New(), Platform, Early);
        var lobby = new Lobby(match, []);
        lobby.Take(match.CaptainId, SeatSource.Captain, isNew: false, at);
        for (var i = 1; i < players; i++)
        {
            lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, at).IsSuccess.ShouldBeTrue();
        }

        return lobby;
    }

    [Fact]
    public void Places_should_be_given_from_the_lowest_and_never_more_than_there_are()
    {
        var lobby = LobbyOf(10, Early);

        lobby.Taken.Select(s => s.SeatNo).ShouldBe(Enumerable.Range(1, 10));
        lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Early).Error.ShouldBe(MatchesErrors.MatchFull);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void The_deadline_should_cancel_a_match_that_is_not_full(int players, bool missed)
    {
        var lobby = LobbyOf(players, Early);

        lobby.MissedGathering(Deadline.AddTicks(-1)).ShouldBeFalse();
        lobby.MissedGathering(Deadline).ShouldBe(missed);
        lobby.MissedGathering(Start).ShouldBeFalse();
    }

    [Fact]
    public void Being_full_only_before_the_free_time_ends_should_not_be_remembered()
    {
        LobbyOf(10, Early).Match.WasFullLate.ShouldBeFalse();
        LobbyOf(10, Start.AddHours(-24)).Match.WasFullLate.ShouldBeTrue();
        LobbyOf(9, Late).Match.WasFullLate.ShouldBeFalse();
    }

    [Theory]
    [InlineData("OYN-7K2Q9M", "7K2Q9M")]
    [InlineData(" oyn-7k2q9m ", "7K2Q9M")]
    [InlineData("7K2Q9M", "7K2Q9M")]
    [InlineData("OYN-7K2Q9", null)]
    [InlineData("OYN-7K2Q90", null)]
    [InlineData("", null)]
    public void A_code_should_be_read_however_it_is_typed(string text, string? code) => InviteCodes.Parse(text).ShouldBe(code);

    [Fact]
    public void New_codes_should_be_readable_back() =>
        Enumerable.Range(0, 200).Select(_ => InviteCodes.New()).ShouldAllBe(c => InviteCodes.Parse(InviteCodes.Prefix + c) == c);

    [Theory]
    [InlineData(null, true)]    // a refusal would tell the hidden rating
    [InlineData(1199, false)]
    [InlineData(1200, true)]
    [InlineData(1500, true)]
    [InlineData(1501, false)]
    public void The_rating_range_should_include_both_ends(int? rating, bool fits) =>
        new Conditions(MatchAccess.Open, 1200, 1500, null).FitsRating(rating).ShouldBe(fits);
}
