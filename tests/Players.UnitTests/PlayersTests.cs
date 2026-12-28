using Common.Data;
using Common.Text;
using Players.Domain;
using Players.Features;
using Shouldly;

namespace Players.UnitTests;

public sealed class PlayersTests
{
    private static readonly PlayersOptions Options = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private static CreateMyProfile.Command Valid => new(Guid.NewGuid(), "Ömər", "Forward", "Yasamal", "Regular");

    private static string? ErrorOf(CreateMyProfile.Command command) =>
        new CreateMyProfile.Validator().Validate(command).Errors.FirstOrDefault()?.PropertyName;

    // ---- names ----

    [Theory]
    [InlineData("Ömər", "omer")]
    [InlineData("İLQAR", "ilqar")]
    [InlineData("Ilqar ışıq", "ilqar isiq")]
    [InlineData("  Rəşad   M. ", "resad m.")]
    [InlineData("Çingiz Ğ", "cingiz g")]
    [InlineData("Фёдор", "федор")]
    public void Folding_should_make_names_easy_to_find(string name, string expected) =>
        NameText.Fold(name).ShouldBe(expected);

    [Theory]
    [InlineData("Əli", true)]
    [InlineData("Rəşad M.", true)]
    [InlineData("Anna-Maria O'Neil", true)]
    [InlineData("Ə", false)]
    [InlineData(" Ə ", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("-Əli", false)]
    [InlineData("Əli7", false)]
    [InlineData("Əli\u0000", false)]
    [InlineData("<b>Əli</b>", false)]
    public void A_name_should_be_letters(string? name, bool valid) => PlayerName.IsValid(name).ShouldBe(valid);

    [Fact]
    public void A_name_should_have_at_most_40_characters()
    {
        PlayerName.IsValid(new string('a', 40)).ShouldBeTrue();
        PlayerName.IsValid(new string('a', 41)).ShouldBeFalse();
    }

    // ---- form ----

    [Fact]
    public void Each_wrong_value_should_be_named()
    {
        ErrorOf(Valid).ShouldBeNull();
        ErrorOf(Valid with { Name = "7" }).ShouldBe("Name");
        ErrorOf(Valid with { Position = "0" }).ShouldBe("Position");
        ErrorOf(Valid with { Position = null! }).ShouldBe("Position");
        ErrorOf(Valid with { District = "Gəncə" }).ShouldBe("District");
        ErrorOf(Valid with { District = null! }).ShouldBe("District");
        ErrorOf(Valid with { Experience = "regular" }).ShouldBe("Experience");
        ErrorOf(Valid with { Experience = null! }).ShouldBe("Experience");
    }

    // ---- rating ----

    [Theory]
    [InlineData("Rare", 1100)]
    [InlineData("Regular", 1200)]
    [InlineData("Club", 1300)]
    public void The_experience_should_set_the_start(string experience, int rating)
    {
        var (player, start) = Player.Create(
            Guid.NewGuid(), "Əli", Position.Forward, "Yasamal", Enum.Parse<Experience>(experience), Options, Now);

        player.Rating.ShouldBe(rating);
        (start.Kind, start.Delta, start.RatingAfter, start.MatchId).ShouldBe((RatingChangeKind.Start, 0, rating, null));
    }

    [Fact]
    public void The_rating_should_be_hidden_until_the_tenth_match()
    {
        var (player, _) = Player.Create(Guid.NewGuid(), "Əli", Position.Forward, "Yasamal", Experience.Regular, Options, Now);

        for (var match = 1; match <= 10; match++)
        {
            player.VisibleRating(Options.NewMatches).ShouldBeNull();
            var change = player.ApplyMatch(Guid.NewGuid(), delta: 5, Options, Now);
            (change.RatingAfter, change.KFactor, change.WasNew).ShouldBe((1200 + (match * 5), (short)48, true));
        }

        player.VisibleRating(Options.NewMatches).ShouldBe(1250);
        var known = player.ApplyMatch(Guid.NewGuid(), delta: 5, Options, Now);
        (known.KFactor, known.WasNew).ShouldBe(((short)24, false));
    }

    [Fact]
    public void A_penalty_should_not_count_as_a_rated_match()
    {
        var (player, _) = Player.Create(Guid.NewGuid(), "Əli", Position.Forward, "Yasamal", Experience.Regular, Options, Now);

        var change = player.ApplyPenalty(Guid.NewGuid(), RatingChangeKind.NoShow, Options, Now);

        (change.Delta, change.RatingAfter, change.KFactor, change.WasNew).ShouldBe((-20, 1180, null, true));
        (player.Rating, player.RatedMatches).ShouldBe((1180, 0));
    }

    // ---- Elo ----

    [Theory]
    [InlineData(1500, 1500, 5, 3, 12, -12)]
    [InlineData(1500, 1500, 2, 2, 0, 0)]
    [InlineData(1700, 1500, 1, 0, 6, -6)]    // expected 0.76
    [InlineData(1700, 1500, 0, 1, -18, 18)]
    [InlineData(1700, 1500, 1, 1, -6, 6)]
    public void The_change_should_depend_on_how_surprising_the_result_is(int a, int b, int scoreA, int scoreB, int deltaA, int deltaB) =>
        DeltasOf([Rated(a), Rated(a)], [Rated(b), Rated(b)], scoreA, scoreB).ShouldBe([deltaA, deltaA, deltaB, deltaB]);

    [Fact]
    public void Only_players_with_a_code_should_change_and_only_on_equal_sides()
    {
        var byHand = Rated(1500) with { ByQr = false };

        DeltasOf([Rated(1500), byHand], [Rated(1500), Rated(1500)], 1, 0).ShouldBe([12, -12, -12]);
        DeltasOf([Rated(1500)], [Rated(1500), byHand], 1, 0).ShouldBeEmpty();
        DeltasOf([], [], 1, 0).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void A_new_player_should_change_twice_as_fast_and_not_show_in_the_changes_of_others(int wins)
    {
        // Whatever the hidden rating is, the others see the same change.
        var isNew = New(wins);

        DeltasOf([Rated(1600), isNew], [Rated(1500), Rated(1700)], 1, 0).ShouldBe([12, 24, -12, -12]);
        DeltasOf([New(wins)], [New(0)], 0, 1).ShouldBe([-24, 24]);
    }

    private static int[] DeltasOf(Participant[] a, Participant[] b, int scoreA, int scoreB) =>
        [.. Elo.Changes(a, b, scoreA, scoreB, Options).Select(c => c.Delta)];

    private static Participant Rated(int rating)
    {
        var player = New(wins: 9).Player;
        player.ApplyMatch(Guid.NewGuid(), rating - player.Rating, Options, Now);
        return new Participant(player, ByQr: true);
    }

    private static Participant New(int wins)
    {
        var (player, _) = Player.Create(Guid.NewGuid(), "Əli", Position.Forward, "Yasamal", Experience.Club, Options, Now);
        for (var i = 0; i < wins; i++)
        {
            player.ApplyMatch(Guid.NewGuid(), delta: 40, Options, Now);
        }

        return new Participant(player, ByQr: true);
    }

    [Fact]
    public void The_options_should_not_allow_showing_the_start()
    {
        var validator = new PlayersOptionsValidator();
        validator.Validate(null, new PlayersOptions()).Succeeded.ShouldBeTrue();
        validator.Validate(null, new PlayersOptions { NewMatches = 0 }).Failed.ShouldBeTrue();
        validator.Validate(null, new PlayersOptions { StartRatingRare = 0 }).Failed.ShouldBeTrue();
        validator.Validate(null, new PlayersOptions { Penalty = 0 }).Failed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("2026-12-31T19:59:00Z", "2026-11-30T20:00:00Z")]
    [InlineData("2026-12-31T20:00:00Z", "2026-12-31T20:00:00Z")]
    public void A_month_should_start_at_midnight_in_Baku(string now, string start) =>
        BakuTime.MonthStart(DateTimeOffset.Parse(now)).ShouldBe(DateTimeOffset.Parse(start));

    /// <summary>The month before may be shorter, and the day is the one in Baku.</summary>
    [Theory]
    [InlineData("2026-12-27T10:00:00Z", "2026-11-27T10:00:00Z")]
    [InlineData("2026-12-31T10:00:00Z", "2026-11-30T10:00:00Z")]
    [InlineData("2027-01-31T21:00:00Z", "2026-12-31T21:00:00Z")]
    [InlineData("2027-03-30T21:00:00Z", "2027-02-27T21:00:00Z")]
    public void A_month_before_should_keep_the_day_and_time_in_Baku(string now, string before) =>
        BakuTime.MonthBefore(DateTimeOffset.Parse(now)).ShouldBe(DateTimeOffset.Parse(before));

    // ---- cursor ----

    [Fact]
    public void A_cursor_should_come_back_and_a_broken_one_should_not()
    {
        var id = Guid.NewGuid();
        Cursor.TryDecode(Cursor.Encode("resad m.", id), out var first, out var decoded).ShouldBeTrue();
        (first, decoded).ShouldBe(("resad m.", id));

        foreach (var broken in new[] { "", "%", "abc", "_____w", Cursor.Encode("a\0", id), Cursor.Encode("a\nb", id) })
        {
            Cursor.TryDecode(broken, out _, out _).ShouldBeFalse(broken);
        }
    }

    [Fact]
    public void A_pair_should_be_the_same_from_both_sides()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        Friendship.Pair(a, b).ShouldBe(Friendship.Pair(b, a));
    }
}
