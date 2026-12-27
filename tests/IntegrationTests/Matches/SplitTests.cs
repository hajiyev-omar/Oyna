using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Matches.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Matches;

/// <summary>The two sides of M-23 and the lists of M-24.</summary>
[Collection(PostgresCollection.Name)]
public sealed class SplitTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly MatchHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- sides ----

    [Fact]
    public async Task A_suggestion_should_be_confirmed_and_then_seen_by_the_players_only()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        var stranger = await _harness.PlayerAsync();

        var suggestion = await JsonOf(await SuggestAsync(match.Captain, match));
        (await ViewAsync(match.Captain, match)).GetProperty("split").ValueKind.ShouldBe(JsonValueKind.Null, "a suggestion is not saved");
        var (a, b) = (IdsOf(suggestion, "sideA"), IdsOf(suggestion, "sideB"));
        (a.Count, b.Count, a.Contains(match.Captain.Id)).ShouldBe((5, 5, true));
        var captainB = suggestion.GetProperty("sideB").GetProperty("captainId").GetGuid();
        b.ShouldContain(captainB);

        var view = await JsonOf(await ConfirmAsync(match.Captain, match, a, b, captainB));

        var split = view.GetProperty("split");
        IdsOf(split, "sideA").ShouldBe(a, ignoreOrder: true);
        IdsOf(split, "sideB").ShouldBe(b, ignoreOrder: true);
        (TextOf(split.GetProperty("sideA"), "averageRating"), TextOf(split, "difference")).ShouldBe(("1500", "0"));
        (await ViewAsync(players[0], match)).GetProperty("split").GetRawText().ShouldBe(split.GetRawText());
        (await ViewAsync(stranger, match)).GetProperty("split").ValueKind.ShouldBe(JsonValueKind.Null);
        await ShouldFailAsync(await SuggestAsync(players[0], match), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await ConfirmAsync(players[0], match, a, b, captainB), HttpStatusCode.Forbidden, "Matches.NotAllowed");
    }

    [Fact]
    public async Task Other_modules_should_read_who_is_in_a_match_and_on_which_side()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        await JsonOf(await LeaveAsync(players[0], match));
        await JsonOf(await JoinAsync(players[0], match));
        var suggestion = await JsonOf(await SuggestAsync(match.Captain, match));
        var (a, b) = (IdsOf(suggestion, "sideA"), IdsOf(suggestion, "sideB"));
        await JsonOf(await ConfirmAsync(match.Captain, match, a, b, b[0]));
        await using var scope = _harness.Api.Services.CreateAsyncScope();
        var facade = scope.ServiceProvider.GetRequiredService<IMatchesQueries>();

        var roster = (await facade.GetRosterAsync(match.Id, default))!;

        roster.Seats.Where(s => s.Side == "A").Select(s => s.PlayerId).ShouldBe(a, ignoreOrder: true);
        roster.Seats.Where(s => s.Side == "B").Select(s => s.PlayerId).ShouldBe(b, ignoreOrder: true);
        (roster.CaptainId, roster.IsCancelled, roster.StartsAt).ShouldBe((match.Captain.Id, false, match.Start));
        (await facade.GetRosterOfBookingAsync(match.BookingId, default))!.MatchId.ShouldBe(match.Id);
        (await FindAsync(match.Start, match.Start.AddTicks(10))).ShouldBe([match.Id]);
        (await FindAsync(match.Start.AddHours(-1), match.Start)).ShouldBeEmpty();
        (await facade.GetRosterAsync(Guid.NewGuid(), default)).ShouldBeNull();

        await JsonOf(await LeaveAsync(players[1], match));
        (await facade.GetRosterAsync(match.Id, default))!.Seats.ShouldNotContain(s => s.PlayerId == players[1].Id);

        async Task<Guid[]> FindAsync(DateTimeOffset from, DateTimeOffset to) =>
            [.. (await facade.FindRostersAsync([match.FieldId], from, to, default)).Select(r => r.MatchId)];
    }

    [Fact]
    public async Task Sides_should_wait_until_the_match_is_full_or_the_deadline_is_over()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match, upTo: 9);
        await ShouldFailAsync(await SuggestAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.NotGathered");

        await JsonOf(await JoinAsync(await _harness.PlayerAsync(), match));
        await JsonOf(await SuggestAsync(match.Captain, match));

        _harness.Clock.SetUtcNow(match.Start.AddHours(-5));
        await JsonOf(await LeaveAsync(players[0], match));
        await ShouldFailAsync(await SuggestAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.NotGathered");
        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));
        await _harness.GatheringEndedAsync(match);   // nine are enough: it was full late
        IdsOf(await JsonOf(await SuggestAsync(match.Captain, match)), "sideB").Count.ShouldBeInRange(4, 5);

    }

    [Fact]
    public async Task Forgotten_sides_should_be_confirmed_once_until_the_end()
    {
        var match = await _harness.MatchAsync();
        var ids = (await _harness.FillAsync(match)).Select(p => p.Id).ToList();
        var forgotten = await _harness.MatchAsync(start: match.Start.AddDays(1));
        await _harness.FillAsync(forgotten);
        List<Guid> a = [match.Captain.Id, .. ids.Take(4)];
        var b = ids.Skip(4).ToList();

        _harness.Clock.SetUtcNow(match.Start.AddHours(1).AddTicks(-1));
        await JsonOf(await SuggestAsync(match.Captain, match));
        await JsonOf(await ConfirmAsync(match.Captain, match, a, b, b[0]));
        await ShouldFailAsync(await ConfirmAsync(match.Captain, match, a, b, b[1]), HttpStatusCode.Conflict, "Matches.Started");

        _harness.Clock.SetUtcNow(forgotten.Start.AddHours(1));
        await ShouldFailAsync(await SuggestAsync(forgotten.Captain, forgotten), HttpStatusCode.Conflict, "Matches.NotActive");
    }

    [Fact]
    public async Task Wrong_sides_should_be_refused()
    {
        var match = await _harness.MatchAsync();
        var ids = (await _harness.FillAsync(match)).Select(p => p.Id).ToList();
        List<Guid> a = [match.Captain.Id, .. ids.Take(4)];
        var b = ids.Skip(4).ToList();

        (List<Guid>? A, List<Guid>? B, Guid Captain)[] wrong =
        [
            (b, a, a[1]),                                   // the captain on side B
            (a, b, a[1]),                                   // the second captain on side A
            (a, b[..4], b[0]),                              // one is missing
            ([.. a[..4], Guid.NewGuid()], b, b[0]),         // a stranger
            ([.. a[..4], b[0]], b, b[0]),                   // one on both sides
            ([.. a, b[4]], b[..4], b[0]),                   // six against four
            (null, null, b[0]),
        ];
        foreach (var (sideA, sideB, captain) in wrong)
        {
            await ShouldFailAsync(await ConfirmAsync(match.Captain, match, sideA, sideB, captain), HttpStatusCode.BadRequest, "Matches.InvalidSplit");
        }

        await JsonOf(await ConfirmAsync(match.Captain, match, a, b, b[0]));
        TextOf((await JsonOf(await ConfirmAsync(match.Captain, match, a, b, b[1]))).GetProperty("split").GetProperty("sideB"), "captainId")
            .ShouldBe(b[1].ToString());
    }

    [Fact]
    public async Task After_the_split_a_replacement_should_get_the_side_and_the_second_captain_should_be_replaced()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        List<Guid> a = [match.Captain.Id, .. players.Take(4).Select(p => p.Id)];
        var b = players.Skip(4).Select(p => p.Id).ToList();
        await JsonOf(await ConfirmAsync(match.Captain, match, a, b, b[0]));

        await JsonOf(await LeaveAsync(players[4], match));   // the captain of side B
        var next = await _harness.PlayerAsync();
        await JsonOf(await JoinAsync(next, match));

        var split = (await ViewAsync(next, match)).GetProperty("split");
        TextOf(split.GetProperty("sideB"), "captainId").ShouldBe(b[1].ToString());
        IdsOf(split, "sideB").ShouldBe([.. b.Skip(1), next.Id], ignoreOrder: true);

        await HandOverAsync(match.Captain, match, players[0]);
        (await ViewAsync(next, match)).GetProperty("split").GetProperty("sideA").GetProperty("captainId").GetGuid().ShouldBe(players[0].Id);
        await HandOverAsync(players[0], match, next);
        (await ViewAsync(next, match)).GetProperty("split").ValueKind.ShouldBe(JsonValueKind.Null, "a captain from side B takes the split away");
    }

    [Fact]
    public async Task No_answer_should_tell_the_rating_of_a_new_player()
    {
        var match = await _harness.MatchAsync(captain: await _harness.PlayerAsync(rating: null));
        var isNew = await _harness.PlayerAsync(rating: null);
        await JsonOf(await JoinAsync(isNew, match));
        await _harness.FillAsync(match);

        var suggestion = await SuggestAsync(match.Captain, match);
        var split = await JsonOf(suggestion);
        var (a, b) = (IdsOf(split, "sideA"), IdsOf(split, "sideB"));
        var confirmed = await ConfirmAsync(match.Captain, match, a, b, split.GetProperty("sideB").GetProperty("captainId").GetGuid());

        b.ShouldContain(isNew.Id, "one new player on each side");
        foreach (var response in new[]
                 {
                     suggestion, confirmed,
                     await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}"),
                     await match.Captain.Http.GetAsync($"{MatchesUrl}/mine"),
                 })
        {
            (await response.Content.ReadAsStringAsync()).ShouldNotContain("1234");
        }

        // 1500 on both sides: with the hidden 1234 counted in it would be 1447.
        (TextOf(split.GetProperty("sideA"), "averageRating"), TextOf(split.GetProperty("sideB"), "averageRating")).ShouldBe(("1500", "1500"));
    }

    // ---- my matches ----

    [Fact]
    public async Task My_matches_should_have_places_requests_and_invitations_apart()
    {
        var me = await _harness.PlayerAsync();
        var captain = await _harness.PlayerAsync(name: "Kənan");
        await _harness.MakeFriendsAsync(captain, me);
        var later = await _harness.MatchAsync(me, start: _harness.Now.AddDays(4));
        var sooner = await _harness.MatchAsync(start: _harness.Now.AddDays(2));
        await JsonOf(await JoinAsync(me, sooner));
        var invited = await _harness.MatchAsync(captain, start: _harness.Now.AddDays(3), access: "Closed");
        await JsonOf(await InviteAsync(invited, me));
        await JsonOf(await LeaveAsync(me, sooner));
        var asked = await _harness.MatchAsync(start: _harness.Now.AddDays(6), access: "OpenByRequest");
        await JsonOf(await JoinAsync(me, asked));
        await JsonOf(await JoinAsync(me, sooner));

        var mine = await JsonOf(await me.Http.GetAsync($"{MatchesUrl}/mine"));

        CardsOf(mine, "upcoming").ShouldBe([(sooner.Id, false, 2), (later.Id, true, 1)]);
        CardsOf(mine, "requests").ShouldBe([(asked.Id, false, 1)]);
        CardsOf(mine, "invitations").ShouldBe([(invited.Id, false, 1)]);
        TextOf(mine.GetProperty("invitations")[0], "invitedBy").ShouldBe("Kənan");
        (await JsonOf(await _harness.WithoutProfile().Http.GetAsync($"{MatchesUrl}/mine"))).GetProperty("upcoming").GetArrayLength().ShouldBe(0);

        _harness.Clock.SetUtcNow(sooner.Start.AddMinutes(30));
        CardsOf(await JsonOf(await me.Http.GetAsync($"{MatchesUrl}/mine")), "upcoming").Count.ShouldBe(2, "a match that is being played stays");
        _harness.Clock.SetUtcNow(asked.Start);
        CardsOf(await JsonOf(await me.Http.GetAsync($"{MatchesUrl}/mine")), "requests").ShouldBeEmpty();
    }

    [Fact]
    public async Task Past_matches_should_be_newest_first_without_those_the_player_left()
    {
        var me = await _harness.PlayerAsync();
        var played = await _harness.MatchAsync(me, start: _harness.Now.AddDays(1));
        var left = await _harness.MatchAsync(start: _harness.Now.AddDays(2));
        await JsonOf(await JoinAsync(me, left));
        await JsonOf(await LeaveAsync(me, left));
        var cancelled = await _harness.MatchAsync(me, start: _harness.Now.AddDays(3));
        await CancelAsync(me, cancelled);
        (await PastAsync(me)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ShouldBe([cancelled.Id]);
        _harness.Clock.SetUtcNow(left.Start.AddHours(2));

        var pageOne = await PastAsync(me, "?pageSize=1");
        var pageTwo = await PastAsync(me, $"?pageSize=1&cursor={pageOne.GetProperty("nextCursor").GetString()}");

        var first = pageOne.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        (first.GetProperty("id").GetGuid(), TextOf(first, "status"), TextOf(first, "takenSeats")).ShouldBe((cancelled.Id, "Cancelled", "1"));
        first.GetProperty("result").ValueKind.ShouldBe(JsonValueKind.Null);
        var second = pageTwo.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        (second.GetProperty("id").GetGuid(), TextOf(second, "status")).ShouldBe((played.Id, "Finished"));
        pageTwo.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
        await ShouldFailAsync(await me.Http.GetAsync($"{MatchesUrl}/mine/past?cursor=x"), HttpStatusCode.BadRequest, "Validation.Cursor");
        await ShouldFailAsync(await me.Http.GetAsync($"{MatchesUrl}/mine/past?pageSize=0"), HttpStatusCode.BadRequest, "Validation.PageSize");
    }

    // ---- helpers ----

    private static Task<HttpResponseMessage> SuggestAsync(TestPlayer player, TestMatch match) =>
        player.Http.PostAsync($"{MatchesUrl}/{match.Id}/split/suggestion", null);

    private static Task<HttpResponseMessage> ConfirmAsync(
        TestPlayer player, TestMatch match, List<Guid>? sideA, List<Guid>? sideB, Guid captainB) =>
        player.Http.PutAsJsonAsync($"{MatchesUrl}/{match.Id}/split", new { sideA, sideB, captainB });

    private static List<Guid> IdsOf(JsonElement split, string side) =>
        [.. split.GetProperty(side).GetProperty("playerIds").EnumerateArray().Select(id => id.GetGuid())];

    private static List<(Guid, bool, int)> CardsOf(JsonElement mine, string list) =>
    [
        .. mine.GetProperty(list).EnumerateArray().Select(c =>
            (c.GetProperty("id").GetGuid(), c.GetProperty("isCaptain").GetBoolean(), c.GetProperty("takenSeats").GetInt32())),
    ];

    private static async Task<JsonElement> PastAsync(TestPlayer player, string query = "") =>
        await JsonOf(await player.Http.GetAsync($"{MatchesUrl}/mine/past{query}"));
}
