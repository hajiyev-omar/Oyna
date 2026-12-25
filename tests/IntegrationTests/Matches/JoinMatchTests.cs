using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Matches;

/// <summary>Getting a place: the open list, requests, invitations, the link and friends the captain writes in.</summary>
[Collection(PostgresCollection.Name)]
public sealed class JoinMatchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly MatchHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- the open list ----

    [Fact]
    public async Task An_open_match_should_give_the_next_place_at_once_and_a_repeat_should_change_nothing()
    {
        var match = await _harness.MatchAsync();
        var player = await _harness.PlayerAsync();
        var requestId = Guid.NewGuid();

        (await JoinedAsAsync(player, match, requestId)).ShouldBe("Member");
        (await JoinedAsAsync(player, match, requestId)).ShouldBe("Member");
        (await JoinedAsAsync(player, match)).ShouldBe("Member");

        var view = await ViewAsync(player, match);
        view.GetProperty("players").EnumerateArray().Select(p => (p.GetProperty("id").GetGuid(), p.GetProperty("seatNo").GetInt32()))
            .ShouldBe([(match.Captain.Id, 1), (player.Id, 2)]);
        TextOf(view.GetProperty("me"), "membership").ShouldBe("Member");
        var other = await _harness.MatchAsync(start: match.Start.AddDays(1));
        await ShouldFailAsync(await JoinAsync(player, other, requestId), HttpStatusCode.Conflict, "Matches.RequestIdReused");
        await ShouldFailAsync(await JoinAsync(_harness.WithoutProfile(), match), HttpStatusCode.NotFound, "Matches.ProfileNotFound");
        await ShouldFailAsync(await JoinAsync(player, other, Guid.Empty), HttpStatusCode.BadRequest, "Validation.RequestId");
    }

    [Fact]
    public async Task The_rating_range_should_stop_rated_players_outside_it_and_say_nothing_about_new_ones()
    {
        var match = await _harness.MatchAsync(min: 1300, max: 1600);
        var inside = await _harness.PlayerAsync(1600);
        var outside = await _harness.PlayerAsync(1601);
        var hidden = await _harness.PlayerAsync(rating: null);   // 1234 inside the module

        TextOf((await ViewAsync(outside, match)).GetProperty("me"), "ratingFits").ShouldBe("False");
        TextOf((await ViewAsync(hidden, match)).GetProperty("me"), "ratingFits").ShouldBe("True");
        (await CodeOf(await JoinAsync(outside, match))).ShouldBe("Matches.RatingOutOfRange");
        (await JoinedAsAsync(inside, match)).ShouldBe("Member");
        (await JoinedAsAsync(hidden, match)).ShouldBe("Member");
    }

    [Fact]
    public async Task Only_two_new_players_should_come_through_the_list_and_invited_ones_should_not_count()
    {
        var match = await _harness.MatchAsync();
        var invited = await _harness.PlayerAsync(rating: null);
        await JoinByCodeAsync(invited, await CodeOfAsync(match));
        var players = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => _harness.PlayerAsync(rating: null)));

        (await JoinedAsAsync(players[0], match)).ShouldBe("Member");
        (await JoinedAsAsync(players[1], match)).ShouldBe("Member");
        (await CodeOf(await JoinAsync(players[2], match))).ShouldBe("Matches.TooManyNewPlayers");

        (await JoinByCodeAsync(players[2], await CodeOfAsync(match))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _harness.TakenAsync(match)).ShouldBe(5);
    }

    [Fact]
    public async Task The_list_should_show_only_open_matches_with_places_that_are_not_mine_soonest_first()
    {
        var me = await _harness.PlayerAsync(1400);
        var day = _harness.Now.AddDays(3);
        var second = await _harness.MatchAsync(start: day.AddHours(2), access: "OpenByRequest", min: 1300, max: 1500, position: "Goalkeeper");
        var first = await _harness.MatchAsync(start: day);
        var closed = await _harness.MatchAsync(start: day, access: "Closed");
        var mine = await _harness.MatchAsync(me, start: day);
        var full = await _harness.MatchAsync(start: day);
        await FillAsync(full);

        var page = await ListAsync(me, day);

        Ids(page).ShouldBe([first.Id, second.Id]);
        page.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
        var item = page.GetProperty("items")[1];
        (TextOf(item, "ratingMin"), TextOf(item, "neededPosition"), TextOf(item, "takenSeats"), TextOf(item, "capacity"))
            .ShouldBe(("1300", "Goalkeeper", "1", "10"));
        item.GetProperty("distanceMeters").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("players")[0].GetRawText().ShouldBe($$"""{"id":"{{second.Captain.Id}}","name":"{{second.Captain.Name}}"}""");
        Ids(page).ShouldNotContain(closed.Id);
        Ids(page).ShouldNotContain(mine.Id);

        _harness.Clock.SetUtcNow(day);   // the first one has started
        Ids(await ListAsync(me, day)).ShouldBe([second.Id]);
    }

    [Fact]
    public async Task The_filters_should_narrow_the_list()
    {
        var day = _harness.Now.AddDays(3);
        var any = await _harness.MatchAsync(start: day);
        var strong = await _harness.MatchAsync(start: day.AddHours(1), min: 1600, max: 1900, position: "Defender");
        (_harness.Api.Fields.Format, _harness.Api.Fields.Latitude) = ("7x7", 40.42);   // 4.4 km to the north
        var far = await _harness.MatchAsync(start: day.AddHours(2));
        var rated = await _harness.PlayerAsync(1400);
        var isNew = await _harness.PlayerAsync(rating: null);
        const string here = "&latitude=40.38&longitude=49.84";

        Ids(await ListAsync(rated, day, "&myLevel=true")).ShouldBe([any.Id, far.Id]);
        Ids(await ListAsync(isNew, day, "&myLevel=true")).ShouldBe([any.Id, strong.Id, far.Id]);
        Ids(await ListAsync(rated, day, "&position=Goalkeeper")).ShouldBe([any.Id, far.Id]);
        Ids(await ListAsync(rated, day, "&position=Defender")).ShouldBe([any.Id, strong.Id, far.Id]);
        Ids(await ListAsync(rated, day, "&format=7x7")).ShouldBe([far.Id]);
        Ids(await ListAsync(rated, day, $"{here}&maxKm=3")).ShouldBe([any.Id, strong.Id]);
        var distances = (await ListAsync(rated, day, here)).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("distanceMeters").GetInt32()).ToList();
        distances[0].ShouldBe(0);
        distances[2].ShouldBeInRange(4400, 4480);

        var pageOne = await ListAsync(rated, day, "&pageSize=2");
        var pageTwo = await ListAsync(rated, day, $"&pageSize=2&cursor={pageOne.GetProperty("nextCursor").GetString()}");
        Ids(pageOne).ShouldBe([any.Id, strong.Id]);
        Ids(pageTwo).ShouldBe([far.Id]);
        pageTwo.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("date=31.12.2026", "Date")]
    [InlineData("position=Keeper", "Position")]
    [InlineData("format=9x9", "Format")]
    [InlineData("maxKm=3", "MaxKm")]
    [InlineData("latitude=40", "Longitude")]
    [InlineData("latitude=95&longitude=49", "Latitude")]
    [InlineData("latitude=40&longitude=49&maxKm=0", "MaxKm")]
    [InlineData("cursor=abc", "Cursor")]
    [InlineData("pageSize=101", "PageSize")]
    public async Task A_bad_filter_should_be_refused(string filter, string property) =>
        await ShouldFailAsync(
            await (await _harness.PlayerAsync()).Http.GetAsync($"{MatchesUrl}?{filter}"), HttpStatusCode.BadRequest, $"Validation.{property}");

    // ---- requests ----

    [Fact]
    public async Task A_request_should_wait_for_the_captain_and_can_be_taken_back_or_declined()
    {
        var match = await _harness.MatchAsync(access: "OpenByRequest");
        var player = await _harness.PlayerAsync(1480, "Goalkeeper");
        var stranger = await _harness.PlayerAsync();

        (await JoinedAsAsync(player, match)).ShouldBe("RequestSent");
        (await JoinedAsAsync(player, match)).ShouldBe("RequestSent");
        TextOf((await ViewAsync(player, match)).GetProperty("me"), "membership").ShouldBe("RequestSent");
        TextOf((await ViewAsync(match.Captain, match)).GetProperty("me"), "requestCount").ShouldBe("1");
        (await _harness.TakenAsync(match)).ShouldBe(1);

        await ShouldFailAsync(await AnswerAsync(stranger, match, player, "accept"), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await AnswerAsync(player, match, stranger, "decline"), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await stranger.Http.GetAsync($"{MatchesUrl}/{match.Id}/requests"), HttpStatusCode.Forbidden, "Matches.NotAllowed");

        (await player.Http.DeleteAsync($"{MatchesUrl}/{match.Id}/requests/mine")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await player.Http.DeleteAsync($"{MatchesUrl}/{match.Id}/requests/mine")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFailAsync(await AnswerAsync(match.Captain, match, player, "accept"), HttpStatusCode.NotFound, "Matches.RequestNotFound");

        await JoinAsync(player, match);
        (await AnswerAsync(match.Captain, match, player, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        TextOf((await ViewAsync(player, match)).GetProperty("me"), "membership").ShouldBe("None");
        (await JoinedAsAsync(player, match)).ShouldBe("RequestSent");   // may ask again

        (await AnswerAsync(match.Captain, match, player, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AnswerAsync(match.Captain, match, player, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.TakenAsync(match)).ShouldBe(2);
    }

    [Fact]
    public async Task The_requests_should_be_in_order_and_hide_the_rating_of_new_players()
    {
        var match = await _harness.MatchAsync(access: "OpenByRequest");
        var rated = await _harness.PlayerAsync(1390, "Goalkeeper");
        var isNew = await _harness.PlayerAsync(rating: null);
        await JoinAsync(rated, match);
        _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await JoinAsync(isNew, match);

        var response = await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}/requests");

        var text = await response.Content.ReadAsStringAsync();
        text.ShouldNotContain("1234");
        text.ShouldNotContain("xperience");
        var requests = await JsonOf(response);
        TextOf(requests, "freeSeats").ShouldBe("9");
        requests.GetProperty("items").EnumerateArray()
            .Select(r => (r.GetProperty("id").GetGuid(), TextOf(r, "position"), TextOf(r, "rating"), r.GetProperty("isNew").GetBoolean()))
            .ShouldBe([(rated.Id, "Goalkeeper", "1390", false), (isNew.Id, "Forward", "", true)]);
    }

    [Fact]
    public async Task The_last_place_should_close_the_other_requests_and_a_free_one_should_let_them_ask_again()
    {
        var match = await _harness.MatchAsync(access: "OpenByRequest");
        await FillAsync(match, upTo: 9);
        var lucky = await _harness.PlayerAsync();
        var late = await _harness.PlayerAsync();
        await JoinAsync(lucky, match);
        await JoinAsync(late, match);

        (await AnswerAsync(match.Captain, match, lucky, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        TextOf((await ViewAsync(late, match)).GetProperty("me"), "membership").ShouldBe("RequestClosed");
        await ShouldFailAsync(await AnswerAsync(match.Captain, match, late, "accept"), HttpStatusCode.Conflict, "Matches.MatchFull");
        await ShouldFailAsync(await JoinAsync(late, match), HttpStatusCode.Conflict, "Matches.MatchFull");

        await FreeAsync(match, lucky);
        (await JoinedAsAsync(late, match)).ShouldBe("RequestSent");
        (await AnswerAsync(match.Captain, match, late, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---- limits ----

    [Fact]
    public async Task The_active_match_limit_and_the_time_should_be_checked_on_every_way_in()
    {
        var player = await _harness.PlayerAsync();
        var one = await _harness.MatchAsync();
        var same = await _harness.MatchAsync(start: one.Start.AddMinutes(30));
        var two = await _harness.MatchAsync(start: one.Start.AddHours(1));   // starts when the first one ends
        var three = await _harness.MatchAsync(start: one.Start.AddDays(1));
        var byRequest = await _harness.MatchAsync(start: one.Start.AddDays(2), access: "OpenByRequest");
        await _harness.MakeFriendsAsync(three.Captain, player);
        await JoinAsync(player, byRequest);

        (await JoinedAsAsync(player, one)).ShouldBe("Member");
        (await CodeOf(await JoinAsync(player, same))).ShouldBe("Matches.TimeOverlap");
        (await CodeOf(await JoinByCodeAsync(player, await CodeOfAsync(same)))).ShouldBe("Matches.TimeOverlap");
        (await JoinedAsAsync(player, two)).ShouldBe("Member");

        (await CodeOf(await JoinAsync(player, three))).ShouldBe("Matches.TooManyActiveMatches");
        (await CodeOf(await JoinByCodeAsync(player, await CodeOfAsync(three)))).ShouldBe("Matches.TooManyActiveMatches");
        (await CodeOf(await WriteInAsync(three, player))).ShouldBe("Matches.TooManyActiveMatches");
        (await CodeOf(await AnswerAsync(byRequest.Captain, byRequest, player, "accept"))).ShouldBe("Matches.TooManyActiveMatches");
        (await CodeOf(await _harness.PostHoldAsync(player, Guid.NewGuid(), one.Start.AddDays(3)))).ShouldBe("Bookings.TooManyActiveBookings");

        _harness.Clock.SetUtcNow(one.Start.AddHours(1));   // the first one is over, its timer has not run
        (await JoinedAsAsync(player, three)).ShouldBe("Member");
    }

    [Fact]
    public async Task A_held_slot_should_count_as_a_match_until_it_runs_out()
    {
        var player = await _harness.PlayerAsync();
        var one = await _harness.MatchAsync();
        var two = await _harness.MatchAsync(start: one.Start.AddDays(1));
        await _harness.HoldAsync(player, two.Start);

        (await CodeOf(await JoinAsync(player, two))).ShouldBe("Matches.TimeOverlap");
        (await JoinedAsAsync(player, one)).ShouldBe("Member");
        var three = await _harness.MatchAsync(start: one.Start.AddDays(2));
        (await CodeOf(await JoinAsync(player, three))).ShouldBe("Matches.TooManyActiveMatches");

        _harness.Clock.Advance(TimeSpan.FromMinutes(10));
        (await JoinedAsAsync(player, two)).ShouldBe("Member");
    }

    // ---- races ----

    [Fact]
    public async Task Of_parallel_joins_for_the_last_place_exactly_one_should_win_in_5_rounds()
    {
        for (var round = 0; round < 5; round++)
        {
            var match = await _harness.MatchAsync();
            await FillAsync(match, upTo: 9);
            var players = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _harness.PlayerAsync()));
            var code = await CodeOfAsync(match);

            var answers = await Task.WhenAll(players.Select(async (p, i) =>
                await CodeOf(i % 2 == 0 ? await JoinAsync(p, match) : await JoinByCodeAsync(p, code))));

            answers.Count(a => a == "OK").ShouldBe(1, string.Join(", ", answers));
            answers.Count(a => a == "Matches.MatchFull").ShouldBe(7);
            (await _harness.TakenAsync(match)).ShouldBe(10);
        }
    }

    [Fact]
    public async Task One_player_joining_many_matches_at_once_should_get_two_in_5_rounds()
    {
        for (var round = 0; round < 5; round++)
        {
            var player = await _harness.PlayerAsync();
            var matches = await Task.WhenAll(Enumerable.Range(1, 6)
                .Select(i => _harness.MatchAsync(start: _harness.Now.AddDays(3).AddHours(2 * i))));

            var answers = await Task.WhenAll(matches.Select(async m => await CodeOf(await JoinAsync(player, m)))
                .Append(HoldCodeAsync(player, _harness.Now.AddDays(4))));

            answers.Count(a => a is "OK" or "Created").ShouldBe(2, string.Join(", ", answers));
        }
    }

    [Fact]
    public async Task Parallel_repeats_of_one_request_should_make_one_place()
    {
        var match = await _harness.MatchAsync();
        var player = await _harness.PlayerAsync();
        var requestId = Guid.NewGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => JoinedAsAsync(player, match, requestId)));

        answers.ShouldAllBe(a => a == "Member");
        (await _harness.TakenAsync(match)).ShouldBe(2);
    }

    [Fact]
    public async Task The_last_join_against_the_gathering_timer_should_end_in_a_full_match_or_a_cancelled_one_in_10_rounds()
    {
        for (var round = 0; round < 10; round++)
        {
            var match = await _harness.MatchAsync(start: _harness.Now.AddDays(2));
            await FillAsync(match, upTo: 9);
            var player = await _harness.PlayerAsync();
            _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));

            var join = JoinAsync(player, match);
            await Task.Delay(round);
            await _harness.GatheringEndedAsync(match);
            var answer = await CodeOf(await join);

            var view = await ViewAsync(match.Captain, match);
            (answer, TextOf(view, "status"), TextOf(view, "takenSeats")).ShouldBeOneOf(
                ("OK", "Active", "10"), ("Matches.NotActive", "Cancelled", "9"));
        }
    }

    // ---- invitations ----

    [Fact]
    public async Task Invited_friends_should_join_a_closed_match_and_nobody_else()
    {
        var match = await _harness.MatchAsync(access: "Closed");
        var friend = await _harness.PlayerAsync();
        var second = await _harness.PlayerAsync();
        var stranger = await _harness.PlayerAsync();
        await _harness.MakeFriendsAsync(match.Captain, friend);
        await _harness.MakeFriendsAsync(second, match.Captain);

        await ShouldFailAsync(await InviteAsync(match.Captain, match, friend, stranger), HttpStatusCode.Conflict, "Matches.NotAFriend");
        await ShouldFailAsync(await friend.Http.GetAsync($"{MatchesUrl}/{match.Id}"), HttpStatusCode.NotFound, "Matches.MatchNotFound");
        await ShouldFailAsync(await JoinAsync(friend, match), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
        await ShouldFailAsync(await InviteAsync(friend, match, second), HttpStatusCode.Forbidden, "Matches.NotAllowed");

        var answer = await JsonOf(await InviteAsync(match.Captain, match, friend, second));
        answer.GetProperty("players").EnumerateArray().Select(p => TextOf(p, "membership")).ShouldBe(["Invited", "Invited"]);
        TextOf((await ViewAsync(friend, match)).GetProperty("me"), "membership").ShouldBe("Invited");

        (await JoinedAsAsync(friend, match)).ShouldBe("Member");
        (await second.Http.PostAsync($"{MatchesUrl}/{match.Id}/invitation/decline", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFailAsync(await JoinAsync(second, match), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
        (await JsonOf(await InviteAsync(match.Captain, match, friend))).GetProperty("players")[0].GetProperty("membership").GetString().ShouldBe("Member");
    }

    [Fact]
    public async Task An_invitation_should_skip_the_range_and_the_approval_but_not_answer_a_request()
    {
        var match = await _harness.MatchAsync(access: "OpenByRequest", min: 1400, max: 1600);
        var weak = await _harness.PlayerAsync(1000);
        var asking = await _harness.PlayerAsync();
        await _harness.MakeFriendsAsync(match.Captain, weak);
        await _harness.MakeFriendsAsync(match.Captain, asking);
        await JoinAsync(asking, match);

        var answer = await JsonOf(await InviteAsync(match.Captain, match, weak, asking));

        answer.GetProperty("players").EnumerateArray().Select(p => TextOf(p, "membership")).ShouldBe(["Invited", "RequestSent"]);
        (await JoinedAsAsync(weak, match)).ShouldBe("Member");
        (await JoinedAsAsync(asking, match)).ShouldBe("RequestSent");
    }

    [Fact]
    public async Task A_whole_team_should_be_invited_by_its_captain_or_deputy_only()
    {
        var match = await _harness.MatchAsync(access: "Closed");
        var (owner, deputy, player) = (await _harness.PlayerAsync(), match.Captain, await _harness.PlayerAsync());
        var team = await TeamAsync((owner, "Captain"), (deputy, "Deputy"), (player, "Player"));
        var foreign = await TeamAsync((owner, "Captain"), (deputy, "Player"));

        var answer = await JsonOf(await InviteTeamAsync(match, team));

        answer.GetProperty("players").EnumerateArray().Select(p => (p.GetProperty("id").GetGuid(), TextOf(p, "membership")))
            .ShouldBe([(owner.Id, "Invited"), (player.Id, "Invited")], ignoreOrder: true);
        (await JoinedAsAsync(player, match)).ShouldBe("Member");
        await ShouldFailAsync(await InviteTeamAsync(match, foreign), HttpStatusCode.Forbidden, "Matches.TeamNotAllowed");
        await ShouldFailAsync(await InviteTeamAsync(match, Guid.NewGuid()), HttpStatusCode.Forbidden, "Matches.TeamNotAllowed");
        await ShouldFailAsync(
            await match.Captain.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/invitations", new { }), HttpStatusCode.BadRequest, "Validation.PlayerIds");
        await ShouldFailAsync(
            await match.Captain.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/invitations", new { teamId = team, playerIds = new[] { player.Id } }),
            HttpStatusCode.BadRequest, "Validation.PlayerIds");
    }

    [Fact]
    public async Task The_link_should_open_without_sign_in_and_give_a_place_until_the_captain_replaces_it()
    {
        var match = await _harness.MatchAsync(access: "Closed", captain: await _harness.PlayerAsync(name: "Rəşad"));
        var player = await _harness.PlayerAsync(900);
        var other = await _harness.PlayerAsync();
        var requestId = Guid.NewGuid();
        await ShouldFailAsync(await player.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link"), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        var link = await JsonOf(await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link"));
        var code = TextOf(link, "code");
        TextOf(link, "url").ShouldBe($"https://oyna.az/d/{code}");

        var page = await JsonOf(await _harness.Api.ClientFor(null).GetAsync($"/api/v1/match-invites/{code.ToLowerInvariant()}"));
        (TextOf(page, "captainName"), TextOf(page, "takenSeats"), TextOf(page, "capacity"), page.GetProperty("matchId").GetGuid())
            .ShouldBe(("Rəşad", "1", "10", match.Id));

        (await JsonOf(await JoinByCodeAsync(player, code, requestId))).GetProperty("matchId").GetGuid().ShouldBe(match.Id);
        (await JsonOf(await player.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link"))).GetProperty("code").GetString().ShouldBe(code);
        await ShouldFailAsync(await player.Http.PostAsync($"{MatchesUrl}/{match.Id}/invite-link", null), HttpStatusCode.Forbidden, "Matches.NotAllowed");

        var fresh = TextOf(await JsonOf(await match.Captain.Http.PostAsync($"{MatchesUrl}/{match.Id}/invite-link", null)), "code");
        fresh.ShouldNotBe(code);
        await ShouldFailAsync(await JoinByCodeAsync(other, code), HttpStatusCode.NotFound, "Matches.InviteNotFound");
        await ShouldFailAsync(
            await _harness.Api.ClientFor(null).GetAsync($"/api/v1/match-invites/{code}"), HttpStatusCode.NotFound, "Matches.InviteNotFound");
        (await JoinByCodeAsync(player, code, requestId)).StatusCode.ShouldBe(HttpStatusCode.OK);   // a repeat
        (await JoinByCodeAsync(other, fresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFailAsync(await JoinByCodeAsync(other, "OYN-000000"), HttpStatusCode.NotFound, "Matches.InviteNotFound");
    }

    [Fact]
    public async Task The_captain_should_write_in_friends_only()
    {
        var match = await _harness.MatchAsync(access: "Closed");
        var friend = await _harness.PlayerAsync();
        var stranger = await _harness.PlayerAsync();
        await _harness.MakeFriendsAsync(match.Captain, friend);
        var requestId = Guid.NewGuid();

        (await WriteInAsync(match, friend, requestId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await WriteInAsync(match, friend, requestId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFailAsync(await WriteInAsync(match, stranger, requestId), HttpStatusCode.Conflict, "Matches.RequestIdReused");
        await ShouldFailAsync(await WriteInAsync(match, stranger), HttpStatusCode.Conflict, "Matches.NotAFriend");
        await ShouldFailAsync(
            await friend.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/seats", new { requestId = Guid.NewGuid(), playerId = stranger.Id }),
            HttpStatusCode.Forbidden, "Matches.NotAllowed");

        (await ViewAsync(friend, match)).GetProperty("players").EnumerateArray()
            .Select(p => (p.GetProperty("id").GetGuid(), p.GetProperty("isWrittenIn").GetBoolean()))
            .ShouldBe([(match.Captain.Id, false), (friend.Id, true)]);
    }

    [Fact]
    public async Task New_conditions_should_apply_to_the_next_players_only()
    {
        var match = await _harness.MatchAsync();
        var inside = await _harness.PlayerAsync(1000);
        var next = await _harness.PlayerAsync(1000);
        await JoinAsync(inside, match);

        await ShouldFailAsync(await ConditionsAsync(inside, match, "Open", 1500, 1700), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await ConditionsAsync(match.Captain, match, "Open", 1700, 1500), HttpStatusCode.BadRequest, "Validation.RatingMax");
        var changed = await JsonOf(await ConditionsAsync(match.Captain, match, "Open", 1500, 1700));

        (TextOf(changed, "ratingMin"), TextOf(changed, "takenSeats")).ShouldBe(("1500", "2"));
        await ShouldFailAsync(await JoinAsync(next, match), HttpStatusCode.Conflict, "Matches.RatingOutOfRange");
        await JsonOf(await ConditionsAsync(match.Captain, match, "Closed", null, null));
        await ShouldFailAsync(await next.Http.GetAsync($"{MatchesUrl}/{match.Id}"), HttpStatusCode.NotFound, "Matches.MatchNotFound");
    }

    [Fact]
    public async Task Nobody_should_get_in_after_the_start_or_into_a_cancelled_match()
    {
        var player = await _harness.PlayerAsync();
        var started = await _harness.MatchAsync();
        var code = await CodeOfAsync(started);
        _harness.Clock.SetUtcNow(started.Start);

        await ShouldFailAsync(await JoinAsync(player, started), HttpStatusCode.Conflict, "Matches.Started");
        await ShouldFailAsync(await JoinByCodeAsync(player, code), HttpStatusCode.Conflict, "Matches.Started");

        var cancelled = await _harness.MatchAsync();
        _harness.Clock.SetUtcNow(cancelled.Start.AddHours(-2));
        await _harness.GatheringEndedAsync(cancelled);
        await ShouldFailAsync(await JoinAsync(player, cancelled), HttpStatusCode.Conflict, "Matches.NotActive");
    }

    [Fact]
    public async Task Codes_should_not_be_tried_without_a_limit()
    {
        await using var factory = new Bookings.ApiFactory(postgres, new() { ["RateLimiting:InviteCodesPerIpPerMinute"] = "3" });
        var client = factory.ClientFor(null);

        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            answers.Add((await client.GetAsync("/api/v1/match-invites/OYN-222222")).StatusCode);
        }

        answers.ShouldBe([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests]);
    }

    // ---- helpers ----

    private Task FillAsync(TestMatch match, int upTo = 10) => _harness.FillAsync(match, upTo);

    /// <summary>The player is out again, by SQL: leaving has its own tests.</summary>
    private Task FreeAsync(TestMatch match, TestPlayer player) => _harness.ExecuteAsync(
        $"UPDATE matches.seats SET status = 'Left', ended_at = created_at WHERE match_id = '{match.Id}' AND player_id = '{player.Id}'");

    private static async Task<string> JoinedAsAsync(TestPlayer player, TestMatch match, Guid? requestId = null) =>
        TextOf(await JsonOf(await JoinAsync(player, match, requestId)), "membership");

    private async Task<string> HoldCodeAsync(TestPlayer player, DateTimeOffset start) =>
        await CodeOf(await _harness.PostHoldAsync(player, Guid.NewGuid(), start));

    private static async Task<string> CodeOfAsync(TestMatch match) =>
        TextOf(await JsonOf(await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link")), "code");

    private static Task<HttpResponseMessage> JoinByCodeAsync(TestPlayer player, string code, Guid? requestId = null) =>
        player.Http.PostAsJsonAsync($"/api/v1/match-invites/{code}/join", new { requestId = requestId ?? Guid.NewGuid() });

    private static Task<HttpResponseMessage> AnswerAsync(TestPlayer captain, TestMatch match, TestPlayer player, string answer) =>
        captain.Http.PostAsync($"{MatchesUrl}/{match.Id}/requests/{player.Id}/{answer}", null);

    private static Task<HttpResponseMessage> InviteAsync(TestPlayer captain, TestMatch match, params TestPlayer[] players) =>
        captain.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/invitations", new { playerIds = players.Select(p => p.Id) });

    private static Task<HttpResponseMessage> InviteTeamAsync(TestMatch match, Guid teamId) =>
        match.Captain.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/invitations", new { teamId });

    private static Task<HttpResponseMessage> ConditionsAsync(TestPlayer player, TestMatch match, string access, int? min, int? max) =>
        player.Http.PutAsJsonAsync($"{MatchesUrl}/{match.Id}/conditions", new { access, ratingMin = min, ratingMax = max });

    private static async Task<JsonElement> ListAsync(TestPlayer player, DateTimeOffset day, string filter = "") =>
        await JsonOf(await player.Http.GetAsync($"{MatchesUrl}?date={day.ToOffset(TimeSpan.FromHours(4)):yyyy-MM-dd}{filter}"));

    private static List<Guid> Ids(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];

    private async Task<Guid> TeamAsync(params (TestPlayer Player, string Role)[] members)
    {
        var id = Guid.NewGuid();
        await _harness.ExecuteAsync($"""
            INSERT INTO teams.teams (id, name, name_key, district, format, join_policy, rating, rated_matches, created_by, request_id, request_hash, created_at)
            VALUES ('{id}', '{id:N}', '{id:N}', 'Yasamal', '5x5', 'ByRequest', 1200, 0, '{members[0].Player.Id}', '{id}', '\x00', now())
            """);
        for (var i = 0; i < members.Length; i++)
        {
            await _harness.ExecuteAsync($"""
                INSERT INTO teams.members (team_id, player_id, place, role, joined_at)
                VALUES ('{id}', '{members[i].Player.Id}', {i + 1}, '{members[i].Role}', now())
                """);
        }

        return id;
    }
}
