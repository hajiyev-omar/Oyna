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
            var change = player.ApplyMatch(Guid.NewGuid(), delta: 5, kFactor: 48, Now);
            change.RatingAfter.ShouldBe(1200 + (match * 5));
        }

        player.VisibleRating(Options.NewMatches).ShouldBe(1250);
    }

    [Fact]
    public void The_options_should_not_allow_showing_the_start()
    {
        var validator = new PlayersOptionsValidator();
        validator.Validate(null, new PlayersOptions()).Succeeded.ShouldBeTrue();
        validator.Validate(null, new PlayersOptions { NewMatches = 0 }).Failed.ShouldBeTrue();
        validator.Validate(null, new PlayersOptions { StartRatingRare = 0 }).Failed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("2026-12-31T19:59:00Z", "2026-11-30T20:00:00Z")]
    [InlineData("2026-12-31T20:00:00Z", "2026-12-31T20:00:00Z")]
    public void A_month_should_start_at_midnight_in_Baku(string now, string start) =>
        BakuTime.MonthStart(DateTimeOffset.Parse(now)).ShouldBe(DateTimeOffset.Parse(start));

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
