using System.Text.Json;
using Fields.Contracts;
using IntegrationTests.Access;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Access.AccessHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Community;

/// <summary>M-41: only a player who has played there writes a review. The entries are made by the scanner, as in life.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ReviewTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AccessHarness _access = new(postgres);
    private readonly ComplexCard _other = new(Guid.NewGuid(), "Xətai Sport", "Küç. 3", [new ComplexField(Guid.NewGuid(), "Meydança №1", "5x5", 1)]);

    public async Task InitializeAsync()
    {
        await ForumHarness.ClearAsync(postgres);
        await _access.InitializeAsync();
        _access.Matches.Api.Fields.Owned[Guid.NewGuid()] = [_other];
    }

    public async Task DisposeAsync() => await _access.DisposeAsync();

    [Fact]
    public async Task Only_a_confirmed_QR_entry_in_a_match_that_is_over_should_allow_a_review()
    {
        var (played, byHand, scannedOnly, absent) = (await _access.PlayerAsync(), await _access.PlayerAsync(), await _access.PlayerAsync(), await _access.PlayerAsync());
        var match = await _access.MatchAsync(played, byHand, scannedOnly, absent);
        var staff = await _access.StaffAsync();
        _access.OpenEntry(match);
        await _access.EnterAsync(staff, played, match);
        await ByHandAsync(staff, byHand, match).ShouldBeAsync("Created");
        await _access.ScannedAsync(staff, scannedOnly, match);
        await ReviewAsync(played).ShouldBeAsync("Community.NotPlayedThere");   // the match is still ahead

        _access.Matches.Clock.SetUtcNow(match.Start.AddMinutes(59));
        await ReviewAsync(played).ShouldBeAsync("Community.NotPlayedThere");
        (await CanReviewAsync(played)).ShouldNotContain(_access.Complex.Id);
        _access.Matches.Clock.SetUtcNow(match.Start.AddMinutes(60));

        var topic = await JsonOf(await ReviewAsync(played));
        TextOf(topic.GetProperty("complex"), "name").ShouldBe("Yasamal Arena");
        topic.GetProperty("complex").GetProperty("id").GetGuid().ShouldBe(_access.Complex.Id);
        foreach (var player in new[] { byHand, scannedOnly, absent })
        {
            await ReviewAsync(player).ShouldBeAsync("Community.NotPlayedThere");
            (await CanReviewAsync(player)).ShouldBeEmpty();
        }

        // Another complex, one that is hidden, none at all.
        await ReviewAsync(played, _other.Id).ShouldBeAsync("Community.NotPlayedThere");
        await ReviewAsync(played, Guid.NewGuid()).ShouldBeAsync("Community.ComplexNotFound");
        (await CanReviewAsync(played)).ShouldBe([_access.Complex.Id]);
        _access.Matches.Api.Fields.Hidden[_access.Complex.Id] = true;
        await ReviewAsync(played).ShouldBeAsync("Community.ComplexNotFound");
        (await ComplexesAsync(played)).ShouldAllBe(c => TextOf(c, "name") != "Yasamal Arena");

        // The others may read and reply.
        await absent.Http.PostReplyAsync(topic.GetProperty("id").GetGuid()).ShouldBeAsync("Created");
    }

    [Fact]
    public async Task The_list_should_start_with_the_complexes_the_player_can_review()
    {
        var player = await _access.PlayerAsync();
        var match = await _access.MatchAsync(player);
        var staff = await _access.StaffAsync();
        _access.OpenEntry(match);
        await _access.EnterAsync(staff, player, match);
        _access.Matches.Clock.SetUtcNow(match.Start.AddHours(1));

        (await ComplexesAsync(player)).Select(c => TextOf(c, "name")).ShouldBe(["Yasamal Arena", "Test Arena", "Xətai Sport"]);
        (await ComplexesAsync(match.Captain)).Select(c => TextOf(c, "name")).ShouldBe(["Test Arena", "Xətai Sport", "Yasamal Arena"]);
    }

    private Task<HttpResponseMessage> ReviewAsync(TestPlayer player, Guid? complexId = null) =>
        player.Http.PostTopicAsync("Yeni örtük haqqında", "Top yaxşı gedir.", "Reviews", complexId ?? _access.Complex.Id);

    private static async Task<JsonElement[]> ComplexesAsync(TestPlayer player) =>
        [.. (await JsonOf(await player.Http.GetAsync($"{ForumCalls.Forum}/complexes"))).GetProperty("items").EnumerateArray()];

    private static async Task<Guid[]> CanReviewAsync(TestPlayer player) =>
        [.. (await ComplexesAsync(player)).Where(c => c.GetProperty("canReview").GetBoolean()).Select(c => c.GetProperty("id").GetGuid())];
}
