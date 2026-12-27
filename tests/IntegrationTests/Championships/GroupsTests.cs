using System.Net;
using System.Text.Json;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>Forming the groups (A-13), the first day and the end.</summary>
[Collection(PostgresCollection.Name)]
public sealed class GroupsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Groups_should_be_even_by_rating_and_stay_as_they_were_formed()
    {
        var id = await _harness.PublishedAsync();
        var teams = await _harness.ApprovedAsync(id, 1100, 1600, null, 1500, 1300, 1400, 1000);   // the new one counts as 1200, not as 1777
        await ShouldFailAsync(await _harness.DoAsync(id, "groups"), HttpStatusCode.Conflict, "Championships.WrongStatus");
        var late = await ApplyAsync(await _harness.TeamAsync(), id);
        await JsonOf(await _harness.DoAsync(id, "close"));
        await ShouldFailAsync(await _harness.DoAsync(id, "groups"), HttpStatusCode.Conflict, "Championships.ApplicationsWaiting");
        await _harness.RejectAsync(id, late);

        var formed = await JsonOf(await _harness.DoAsync(id, "groups"));
        TextOf(formed, "status").ShouldBe("Closed");
        Describe(formed).ShouldBe("A: 1600/1 1300/4 new/5 | B: 1500/2 1400/3 1100/6 1000/7");
        var draw = formed.GetProperty("draw");
        TextOf(draw.GetProperty("groups")[0].GetProperty("teams")[0], "id").ShouldBe(teams[1].Id.ToString());

        // A second press, also after a rating has changed.
        await _harness.ExecuteAsync($"UPDATE teams.teams SET rating = 1900 WHERE id = '{teams[6].Id}'");
        (await JsonOf(await _harness.DoAsync(id, "groups"))).GetProperty("draw").GetRawText().ShouldBe(draw.GetRawText());
        (await JsonOf(await teams[0].Captain.GetAsync($"{Url}/{id}"))).GetProperty("draw").GetRawText().ShouldBe(draw.GetRawText());
        (await _harness.LogAsync(id)).ShouldEndWith("RegistrationClosed ApplicationRejected GroupsFormed");

        await ShouldFailAsync(await _harness.RejectAsync(id, await ApplicationOfAsync(id, teams[0])), HttpStatusCode.Conflict, "Championships.GroupsFormed");
        await ShouldFailAsync(
            await _harness.DoAsync(id, "reopen", new { registrationUntil = _harness.Today }), HttpStatusCode.Conflict, "Championships.GroupsFormed");
    }

    [Fact]
    public async Task A_team_short_the_registration_should_open_again_and_the_groups_be_formed()
    {
        var id = await _harness.PublishedAsync(("system", "PlayOff"), ("places", 4));
        await _harness.ApprovedAsync(id, 1500, 1400, 1300);
        await JsonOf(await _harness.DoAsync(id, "close"));
        TextOf(await RefusedAsync(await _harness.DoAsync(id, "groups"), HttpStatusCode.Conflict, "Championships.NotEnoughTeams"), "needed")
            .ShouldBe("4");
        await ShouldFailAsync(await PostApplicationAsync(await _harness.TeamAsync(), id), HttpStatusCode.Conflict, "Championships.RegistrationClosed");

        await JsonOf(await _harness.DoAsync(id, "reopen", new { registrationUntil = _harness.Today.AddDays(2) }));
        await _harness.ApprovedAsync(id, 1600);
        await JsonOf(await _harness.DoAsync(id, "close"));

        Describe(await JsonOf(await _harness.DoAsync(id, "groups"))).ShouldBe(": 1600/1 1500/2 1400/3 1300/4");
    }

    [Fact]
    public async Task The_championship_should_start_by_itself_and_be_finished_by_the_admin()
    {
        var (start, end) = (_harness.Today.AddDays(20), _harness.Today.AddDays(27));
        var id = await FormedAsync();
        (await _harness.TimersAsync(id))[^1].ShouldBe(MidnightOf(start).AddSeconds(60));

        _harness.MoveTo(start.AddDays(-1), new TimeSpan(23, 59, 59));
        await _harness.TimerAsync(id);
        (await _harness.StatusAsync(id)).ShouldBe("Closed");
        await _harness.TimerAtAsync(id, start);
        (await _harness.StatusAsync(id)).ShouldBe("Running");

        var locked = await _harness.ChangeAsync(id, ("startsOn", start.AddDays(1)), ("endsOn", end.AddDays(1)));
        ListOf(await RefusedAsync(locked, HttpStatusCode.Conflict, "Championships.FieldsLocked"), "fields").ShouldBe(["startsOn", "endsOn"]);
        await JsonOf(await _harness.ChangeAsync(id, ("name", new { az = "Yaz Kuboku", ru = "Весенний кубок", en = "Spring Cup" })));

        await ShouldFailAsync(await _harness.DoAsync(id, "finish"), HttpStatusCode.Conflict, "Championships.NotOverYet");
        _harness.MoveTo(end);
        TextOf(await JsonOf(await _harness.DoAsync(id, "finish")), "status").ShouldBe("Finished");
        await ShouldFailAsync(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }), HttpStatusCode.Conflict, "Championships.WrongStatus");
        (await _harness.LogAsync(id)).ShouldEndWith("GroupsFormed Changed Finished");
    }

    [Fact]
    public async Task A_timer_of_the_old_start_should_not_start_the_championship_after_the_start_moved()
    {
        var (old, moved) = (_harness.Today.AddDays(20), _harness.Today.AddDays(23));
        var id = await FormedAsync();
        await JsonOf(await _harness.ChangeAsync(id, ("startsOn", moved)));
        (await _harness.TimersAsync(id)).TakeLast(2).ShouldBe([MidnightOf(old).AddSeconds(60), MidnightOf(moved).AddSeconds(60)]);

        await _harness.TimerAtAsync(id, old);
        (await _harness.StatusAsync(id)).ShouldBe("Closed");

        await _harness.TimerAtAsync(id, moved);
        (await _harness.StatusAsync(id)).ShouldBe("Running");
    }

    [Fact]
    public async Task Groups_that_are_formed_after_the_first_day_should_start_the_championship()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        await _harness.ApprovedAsync(id, null, null, null);
        await JsonOf(await _harness.DoAsync(id, "close"));
        _harness.MoveTo(_harness.Today.AddDays(21));

        TextOf(await JsonOf(await _harness.DoAsync(id, "groups")), "status").ShouldBe("Running");
    }

    [Fact]
    public async Task Two_admins_should_form_the_groups_once()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        await _harness.ApprovedAsync(id, 1300, 1400, null);
        await JsonOf(await _harness.DoAsync(id, "close"));

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ => await JsonOf(await _harness.DoAsync(id, "groups"))));

        answers.Select(a => a.GetProperty("draw").GetRawText()).Distinct().Count().ShouldBe(1);
        (await _harness.LogAsync(id)).Split(' ').Count(a => a == "GroupsFormed").ShouldBe(1);
    }

    /// <summary>A league with three teams and one group, 20 days before the start.</summary>
    private async Task<Guid> FormedAsync()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        await _harness.ApprovedAsync(id, 1300, 1400, null);
        await JsonOf(await _harness.DoAsync(id, "close"));
        await JsonOf(await _harness.DoAsync(id, "groups"));
        return id;
    }

    private Task<Guid> ApplicationOfAsync(Guid id, TestTeam team) =>
        _harness.ScalarAsync<Guid>($"SELECT id FROM championships.applications WHERE championship_id = '{id}' AND team_id = '{team.Id}'");

    /// <summary>Groups with the ratings and the order of their teams.</summary>
    private static string Describe(JsonElement championship) => string.Join(" | ",
        championship.GetProperty("draw").GetProperty("groups").EnumerateArray().Select(g => $"{TextOf(g, "name")}: " + string.Join(' ',
            g.GetProperty("teams").EnumerateArray()
                .Select(t => $"{(t.GetProperty("isNew").GetBoolean() ? "new" : TextOf(t, "rating"))}/{TextOf(t, "order")}"))));
}
