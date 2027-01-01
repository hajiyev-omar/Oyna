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

    /// <summary>The apps have a text for each of these. A new reason of a cancellation goes to a new field, not in here.</summary>
    [Fact]
    public void The_reasons_should_be_the_ones_that_the_apps_know() =>
        Enum.GetNames<CancelReason>().ShouldBe(["ByCaptain", "NotGathered", "ByOwner", "ByAdmin", "HoldExpired"]);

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

    /// <summary>The change to conflict 14: full after the free time, then at most two empty places at the deadline.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void A_match_that_was_full_late_should_survive_with_two_empty_places(int leavers, bool missed)
    {
        var lobby = LobbyOf(10, Early);   // full since long before, so only the first leave can notice it
        LeaveLast(lobby, leavers, Late);

        lobby.Match.WasFullLate.ShouldBeTrue();
        lobby.MissedGathering(Deadline).ShouldBe(missed);
    }

    [Fact]
    public void A_match_that_was_full_only_in_the_free_time_should_be_cancelled_for_one_empty_place()
    {
        var lobby = LobbyOf(10, Early);
        LeaveLast(lobby, 1, Start.AddHours(-24).AddTicks(-1));

        lobby.Match.WasFullLate.ShouldBeFalse();
        lobby.MissedGathering(Deadline).ShouldBeTrue();
    }

    [Fact]
    public void Removing_should_never_be_late()
    {
        var lobby = LobbyOf(10, Early);
        var removed = lobby.Taken.Last();

        lobby.Remove(removed.PlayerId, Late).IsSuccess.ShouldBeTrue();

        (removed.Status, removed.IsLate, lobby.Match.WasFullLate).ShouldBe((SeatStatus.Removed, false, true));
        lobby.NeedsInvitation(removed.PlayerId).ShouldBeTrue();
    }

    /// <summary>The captain cannot cancel a match that was full late, so removing players must not do it either.</summary>
    [Fact]
    public void Places_freed_by_the_captain_should_not_count_in_a_match_that_was_full_late()
    {
        var lobby = LobbyOf(10, Early);
        RemoveLast(lobby, 5, Late);
        lobby.MissedGathering(Deadline).ShouldBeFalse();

        LeaveLast(lobby, 2, Late);
        lobby.MissedGathering(Deadline).ShouldBeFalse();
        LeaveLast(lobby, 1, Late);
        lobby.MissedGathering(Deadline).ShouldBeTrue();   // three left by themselves
    }

    [Fact]
    public void The_last_player_of_a_place_should_decide_whether_it_counts()
    {
        var lobby = LobbyOf(10, Early);
        RemoveLast(lobby, 3, Late);
        for (var i = 0; i < 3; i++)
        {
            lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Late.AddMinutes(1)).IsSuccess.ShouldBeTrue();
        }

        LeaveLast(lobby, 3, Late.AddMinutes(2));

        lobby.MissedGathering(Deadline).ShouldBeTrue();
    }

    [Fact]
    public void Places_freed_by_the_captain_should_count_while_the_match_can_still_be_cancelled()
    {
        var lobby = LobbyOf(10, Early);
        RemoveLast(lobby, 1, Start.AddHours(-24).AddTicks(-1));

        lobby.MissedGathering(Deadline).ShouldBeTrue();
    }

    [Fact]
    public void The_place_of_a_late_leaver_should_go_first_and_only_once()
    {
        var lobby = LobbyOf(9, Early);   // place 10 is free
        var leaver = lobby.Taken.Single(s => s.SeatNo == 4);
        lobby.Leave(leaver.PlayerId, Late).Value.ShouldBeTrue();

        var replacement = lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Late).Value;
        var next = lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Late).Value;

        (replacement.SeatNo, leaver.ReplacedBySeatId, next.SeatNo).ShouldBe((4, replacement.Id, 10));
    }

    [Theory]
    [InlineData(10, -25, true)]
    [InlineData(10, -24, false)]
    [InlineData(9, -5, true)]
    [InlineData(9, 0, false)]
    public void A_full_match_should_not_be_cancelled_after_the_free_time(int players, int hours, bool can) =>
        LobbyOf(players, Early).CanBeCancelled(Start.AddHours(hours)).ShouldBe(can);

    private static void LeaveLast(Lobby lobby, int count, DateTimeOffset at) =>
        lobby.Taken.TakeLast(count).ToList().ForEach(s => lobby.Leave(s.PlayerId, at).IsSuccess.ShouldBeTrue());

    private static void RemoveLast(Lobby lobby, int count, DateTimeOffset at) =>
        lobby.Taken.TakeLast(count).ToList().ForEach(s => lobby.Remove(s.PlayerId, at).IsSuccess.ShouldBeTrue());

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
