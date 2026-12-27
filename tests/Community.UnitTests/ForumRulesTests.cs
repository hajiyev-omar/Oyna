using Community.Domain;
using Shouldly;

namespace Community.UnitTests;

public sealed class ForumRulesTests
{
    [Fact]
    public void Text_should_stay_as_it_was_typed()
    {
        const string typed = "<b>Salam</b> & 5 < 6\n\n  - bir\n  - iki";

        ForumRules.CleanText($" \n{typed.Replace("\n", "\r\n")}\t ").ShouldBe(typed);
    }

    [Fact]
    public void A_title_should_be_one_line() => ForumRules.CleanTitle("  Yasamal \n Arena:   yeni\törtük? ").ShouldBe("Yasamal Arena: yeni örtük?");

    [Theory]
    [InlineData("👍", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData(" \n ", false)]
    [InlineData("\u200b\u200d", false)]
    [InlineData("a\0b", false)]
    [InlineData("a\u001bb", false)]
    [InlineData("a\nb\tc", true)]
    public void Something_visible_should_be_needed_and_no_control_characters(string text, bool isValid) =>
        ForumRules.IsText(text, 1, ForumRules.MaxText).ShouldBe(isValid);

    /// <summary>As PostgreSQL counts them in its CHECK: an emoji is one.</summary>
    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Length_should_count_characters_and_not_halves_of_them(int count, bool isValid) =>
        ForumRules.IsText(string.Concat(Enumerable.Repeat("🥅", count)), ForumRules.MinTitle, ForumRules.MaxTitle).ShouldBe(isValid);

    [Fact]
    public void A_quote_should_not_cut_a_character_in_two()
    {
        var quote = ForumRules.Quote(string.Concat(Enumerable.Repeat("🥅", 150)));

        quote.ShouldBe(string.Concat(Enumerable.Repeat("🥅", ForumRules.QuoteLength)));
        ForumRules.Quote("qısa").ShouldBe("qısa");
    }

    [Fact]
    public void A_ban_should_last_14_days_and_never_get_shorter()
    {
        var now = new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
        var ban = new WritingBan { PlayerId = Guid.NewGuid() };

        ban.Extend(now);
        ban.Until.ShouldBe(now.AddDays(14));
        ban.Extend(now.AddDays(-3));
        ban.Until.ShouldBe(now.AddDays(14));
        ban.Extend(now.AddDays(3));
        ban.Until.ShouldBe(now.AddDays(17));
    }
}
