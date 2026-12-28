using System.Net;
using System.Text.Json;
using Common.Identity;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>What players see: M-42, M-43 and the choice of M-44.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PlayerChampionshipTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- M-42 ----

    [Fact]
    public async Task The_list_should_have_two_tabs_without_drafts()
    {
        var player = _harness.Api.ClientFor(Guid.NewGuid(), Roles.Player);
        var today = _harness.Today;
        var draft = await _harness.DraftAsync();
        var later = await _harness.PublishedAsync(("startsOn", today.AddDays(22)));
        var closed = await _harness.PublishedAsync(("startsOn", today.AddDays(21)));
        await JsonOf(await _harness.DoAsync(closed, "close"));
        Guid[] same = [.. (await Task.WhenAll(_harness.PublishedAsync(), _harness.PublishedAsync(), _harness.PublishedAsync())).Order()];
        var early = await CancelledAsync(26);
        var late = await CancelledAsync(28);

        (await AllAsync(player, "tab=Active", [draft, later, closed, .. same, early, late])).ShouldBe([.. same, closed, later]);
        (await AllAsync(player, "tab=Past", [draft, later, closed, .. same, early, late])).ShouldBe([late, early]);

        async Task<Guid> CancelledAsync(int end)
        {
            var id = await _harness.PublishedAsync(("endsOn", today.AddDays(end)));
            await JsonOf(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }));
            return id;
        }
    }

    [Theory]
    [InlineData("tab=active", "Validation.Tab")]
    [InlineData("filter=1", "Validation.Filter")]
    [InlineData("pageSize=51", "Validation.PageSize")]
    [InlineData("cursor=abc", "Validation.Cursor")]
    public async Task A_wrong_filter_should_be_refused(string query, string code) =>
        await ShouldFailAsync(
            await _harness.Api.ClientFor(Guid.NewGuid(), Roles.Player).GetAsync($"{Url}?{query}"), HttpStatusCode.BadRequest, code);

    [Fact]
    public async Task Suitable_should_mean_that_my_team_can_apply_now()
    {
        var team = await _harness.TeamAsync(players: 6, rating: 1300);
        var open = await _harness.PublishedAsync();
        var strong = await _harness.PublishedAsync(("minTeamRating", 1301));
        var large = await _harness.PublishedAsync(("squadSize", 7));
        var applied = await _harness.PublishedAsync();
        await ApplyAsync(team, applied);
        var closed = await _harness.PublishedAsync();
        await JsonOf(await _harness.DoAsync(closed, "close"));
        var full = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        await _harness.ApprovedAsync(full, null, null, null);
        var taken = await _harness.PublishedAsync();   // two of six play there for somebody else
        await ApplyAsync(await _harness.TeamAsync(players: 3, shared: team.Players.TakeLast(2)), taken);
        Guid[] all = [open, strong, large, applied, closed, full, taken];

        (await AllAsync(team.Captain, "filter=Suitable", all)).ShouldBe([open]);
        (await AllAsync(team.Captain, "filter=Suitable&tab=Past", all)).ShouldBeEmpty();
        (await AllAsync(team.Captain, "filter=Corporate", all)).ShouldBeEmpty();
        var deputy = _harness.Api.ClientFor(team.Players[1], Roles.Player);
        (await AllAsync(deputy, "filter=Suitable", all)).ShouldBeEmpty();

        // After midnight nobody can apply, even if the timer is late.
        _harness.MoveTo(_harness.Today.AddDays(11));
        (await AllAsync(team.Captain, "filter=Suitable", all)).ShouldBeEmpty();
    }

    // ---- M-43 ----

    [Fact]
    public async Task The_details_should_show_every_requirement_apart()
    {
        var id = await _harness.PublishedAsync(("minTeamRating", 1400), ("places", 16));
        var team = await _harness.TeamAsync(players: 6, rating: 1300);
        await ApplyAsync(await _harness.TeamAsync(players: 3, rating: 1400, shared: team.Players.TakeLast(2)), id);

        var json = await JsonOf(await team.Captain.GetAsync($"{Url}/{id}"));
        json.GetProperty("name").GetRawText().ShouldBe("""{"az":"Qış Kuboku","ru":"Зимний кубок","en":"Winter Cup"}""");
        (TextOf(json, "plannedGroups"), TextOf(json, "teams"), TextOf(json, "places"), TextOf(json, "squadSize")).ShouldBe(("4", "0", "16", "5"));
        (json.GetProperty("isOpen").GetBoolean(), json.GetProperty("isFull").GetBoolean()).ShouldBe((true, false));
        json.GetProperty("prizesMinor").GetRawText().ShouldBe("""{"first":80000,"second":30000,"third":null}""");
        TextOf(json.GetProperty("complexes")[0], "address").ShouldBe("Test küç. 1");
        TextOf(json.GetProperty("myTeams").EnumerateArray().ShouldHaveSingleItem(), "name").ShouldBe(team.Name);
        var mine = json.GetProperty("team");
        mine.GetProperty("requirements").GetRawText().ShouldBe(
            """[{"code":"FreePlayers","isMet":false,"needed":5,"current":4},{"code":"RosterSize","isMet":true,"needed":5,"current":6},{"code":"TeamRating","isMet":false,"needed":1400,"current":1300}]""");
        (TextOf(mine, "cannotApply"), mine.GetProperty("application").ValueKind).ShouldBe(("RequirementsNotMet", JsonValueKind.Null));

        // Everybody else sees the championship without a team.
        var other = await JsonOf(await _harness.Api.ClientFor(team.Players[1], Roles.Player).GetAsync($"{Url}/{id}"));
        (other.GetProperty("myTeams").GetArrayLength(), other.GetProperty("team").ValueKind).ShouldBe((0, JsonValueKind.Null));
        await ShouldFailAsync(await team.Captain.GetAsync($"{Url}/{id}?teamId={Guid.NewGuid()}"), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(await team.Captain.GetAsync($"{Url}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "Championships.NotFound");
        await ShouldFailAsync(
            await team.Captain.GetAsync($"{Url}/{await _harness.DraftAsync()}"), HttpStatusCode.NotFound, "Championships.NotFound");
    }

    [Fact]
    public async Task A_new_team_should_see_no_rating()
    {
        var id = await _harness.PublishedAsync(("minTeamRating", 1400));
        var team = await _harness.TeamAsync(rating: null);

        var mine = (await JsonOf(await team.Captain.GetAsync($"{Url}/{id}"))).GetProperty("team");

        mine.GetProperty("requirements")[2].GetRawText().ShouldBe("""{"code":"TeamRating","isMet":false,"needed":1400,"current":null}""");
    }

    [Fact]
    public async Task The_captain_should_follow_the_application()
    {
        var id = await _harness.PublishedAsync();
        var team = await _harness.TeamAsync();
        var application = await ApplyAsync(team, id);
        (await MineAsync()).ShouldBe("AlreadyApplied Waiting ");

        await _harness.RejectAsync(id, application, "Heyət natamamdır");
        (await MineAsync()).ShouldBe(" Rejected Heyət natamamdır");
        await ApplyAsync(team, id);   // at the same moment of the clock
        (await MineAsync()).ShouldBe("AlreadyApplied Waiting ");
        await JsonOf(await _harness.DoAsync(id, "close"));
        (await MineAsync()).ShouldBe("RegistrationClosed Waiting ");

        async Task<string> MineAsync()
        {
            var mine = (await JsonOf(await team.Captain.GetAsync($"{Url}/{id}"))).GetProperty("team");
            var last = mine.GetProperty("application");
            return $"{TextOf(mine, "cannotApply")} {TextOf(last, "status")} {TextOf(last, "rejectReason")}";
        }
    }

    [Fact]
    public async Task The_captain_of_two_teams_should_see_the_one_that_matters()
    {
        var id = await _harness.PublishedAsync();
        var small = await _harness.TeamAsync(players: 1);
        var fit = await _harness.TeamAsync(players: 5);
        // One person is the captain of both; the names decide who is first.
        await _harness.ExecuteAsync($"""
            UPDATE teams.members SET player_id = '{small.CaptainId}' WHERE team_id = '{fit.Id}' AND player_id = '{fit.CaptainId}';
            UPDATE teams.teams SET name = '0{small.Name[..10]}' WHERE id = '{small.Id}';
            """);

        async Task<string> ShownAsync(string query = "") =>
            TextOf((await JsonOf(await small.Captain.GetAsync($"{Url}/{id}{query}"))).GetProperty("team"), "id");

        (await ShownAsync()).ShouldBe(fit.Id.ToString());
        (await ShownAsync($"?teamId={small.Id}")).ShouldBe(small.Id.ToString());
        await JsonOf(await _harness.DoAsync(id, "close"));
        (await ShownAsync()).ShouldBe(small.Id.ToString());   // nobody can apply: the first by name
    }

    // ---- M-44 ----

    [Fact]
    public async Task The_captain_should_see_who_plays_for_another_team()
    {
        var id = await _harness.PublishedAsync();
        var team = await _harness.TeamAsync(players: 6);
        await ApplyAsync(await _harness.TeamAsync(players: 4, shared: [team.Players[3]]), id);

        var json = await JsonOf(await team.Captain.GetAsync($"{Url}/{id}/teams/{team.Id}/players"));
        TextOf(json, "squadSize").ShouldBe("5");
        json.GetProperty("players").EnumerateArray().Select(IdOf).ShouldBe(team.Players);   // the captain first
        json.GetProperty("players").EnumerateArray().Where(p => p.GetProperty("isTaken").GetBoolean()).Select(IdOf)
            .ShouldBe([team.Players[3]]);
        json.GetProperty("players")[0].GetRawText().ShouldBe(
            $$"""{"isTaken":false,"id":"{{team.CaptainId}}","name":"{{$"P{team.CaptainId:N}"[..12]}}","position":"Forward","rating":1500,"isNew":false}""");

        // Their own squad is not "another team".
        await ApplyAsync(team, id, team.Players.Where(p => p != team.Players[3]));
        (await JsonOf(await team.Captain.GetAsync($"{Url}/{id}/teams/{team.Id}/players"))).GetProperty("players").EnumerateArray()
            .Count(p => p.GetProperty("isTaken").GetBoolean()).ShouldBe(1);

        var deputy = _harness.Api.ClientFor(team.Players[1], Roles.Player);
        await ShouldFailAsync(await deputy.GetAsync($"{Url}/{id}/teams/{team.Id}/players"), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(
            await team.Captain.GetAsync($"{Url}/{Guid.NewGuid()}/teams/{team.Id}/players"), HttpStatusCode.NotFound, "Championships.NotFound");
    }

    /// <summary>All pages, two at a time. The database has championships of other tests: only <paramref name="mine"/> are returned.</summary>
    private static async Task<List<Guid>> AllAsync(HttpClient client, string query, Guid[] mine)
    {
        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await JsonOf(await client.GetAsync($"{Url}?{query}&pageSize=2{(cursor is null ? "" : $"&cursor={cursor}")}"));
            ids.AddRange(page.GetProperty("items").EnumerateArray().Select(IdOf));
            cursor = page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);

        ids.Distinct().Count().ShouldBe(ids.Count);
        return [.. ids.Where(mine.Contains)];
    }
}
