using System.Net;
using System.Text.Json;
using Npgsql;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>Applications with squads and the decisions about them (M-44, A-13).</summary>
[Collection(PostgresCollection.Name)]
public sealed class ApplicationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- applying ----

    [Fact]
    public async Task A_captain_should_apply_with_a_squad_and_a_repeat_should_not_apply_again()
    {
        var id = await _harness.PublishedAsync();
        var team = await _harness.TeamAsync(players: 7);
        var requestId = Guid.NewGuid();
        var squad = team.Players.Skip(2).ToList();   // without the captain

        var response = await PostApplicationAsync(team, id, squad, requestId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var application = await JsonOf(response);
        (TextOf(application, "status"), TextOf(application, "teamId"), TextOf(application, "rejectReason"))
            .ShouldBe(("Waiting", team.Id.ToString(), string.Empty));
        application.GetProperty("playerIds").EnumerateArray().Select(p => p.GetGuid()).ShouldBe(squad.Order());

        var repeated = await PostApplicationAsync(team, id, squad.AsEnumerable().Reverse(), requestId);
        repeated.StatusCode.ShouldBe(HttpStatusCode.OK);
        IdOf(await JsonOf(repeated)).ShouldBe(IdOf(application));
        await ShouldFailAsync(
            await PostApplicationAsync(team, id, team.Players.Take(5), requestId), HttpStatusCode.Conflict, "Championships.RequestIdReused");
        await ShouldFailAsync(await PostApplicationAsync(team, id), HttpStatusCode.Conflict, "Championships.AlreadyApplied");

        // The players are busy only here: another championship is free for them.
        (await PostApplicationAsync(team, await _harness.PublishedAsync(), squad)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var view = await _harness.AdminViewAsync(id);
        (TextOf(view, "teams"), TextOf(view, "waiting"), TextOf(view, "version")).ShouldBe(("0", "1", "2"));
    }

    [Fact]
    public async Task Only_the_captain_should_apply()
    {
        var id = await _harness.PublishedAsync();
        var (team, other) = (await _harness.TeamAsync(), await _harness.TeamAsync());
        var deputy = _harness.Api.ClientFor(team.Players[1], Common.Identity.Roles.Player);

        await ShouldFailAsync(await PostApplicationAsync(team, id, by: deputy), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(await PostApplicationAsync(team, id, by: other.Captain), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(
            await PostApplicationAsync(team with { Id = Guid.NewGuid() }, id), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(await PostApplicationAsync(team, Guid.NewGuid()), HttpStatusCode.NotFound, "Championships.NotFound");
        await ShouldFailAsync(await PostApplicationAsync(team, await _harness.DraftAsync()), HttpStatusCode.NotFound, "Championships.NotFound");
    }

    [Fact]
    public async Task The_squad_should_be_the_exact_number_of_free_players_of_the_team()
    {
        var id = await _harness.PublishedAsync();
        var first = await _harness.TeamAsync(players: 5);
        var shared = first.Players[4];
        var team = await _harness.TeamAsync(players: 6, shared: [shared]);
        await ApplyAsync(first, id);

        await ShouldFailAsync(await PostApplicationAsync(team, id, team.Players.Take(4)), HttpStatusCode.BadRequest, "Championships.SquadSize");
        await ShouldFailAsync(await PostApplicationAsync(team, id, team.Players.Take(6)), HttpStatusCode.BadRequest, "Championships.SquadSize");
        await ShouldFailAsync(await PostApplicationAsync(team, id, []), HttpStatusCode.BadRequest, "Validation.PlayerIds");
        await ShouldFailAsync(
            await PostApplicationAsync(team, id, [.. team.Players.Take(4), team.Players[0]]), HttpStatusCode.BadRequest, "Validation.PlayerIds");

        var stranger = Guid.NewGuid();
        var refused = await PostApplicationAsync(team, id, [.. team.Players.Take(4), stranger]);
        ListOf(await RefusedAsync(refused, HttpStatusCode.Conflict, "Championships.NotInTeam"), "players").ShouldBe([stranger.ToString()]);
        refused = await PostApplicationAsync(team, id, [.. team.Players.Take(4), shared]);
        ListOf(await RefusedAsync(refused, HttpStatusCode.Conflict, "Championships.PlayerTaken"), "players").ShouldBe([shared.ToString()]);

        await ApplyAsync(team, id);
    }

    [Fact]
    public async Task Requirements_should_be_named()
    {
        var id = await _harness.PublishedAsync(("minTeamRating", 1500));

        var small = await PostApplicationAsync(await _harness.TeamAsync(players: 4, rating: 1499), id);
        ListOf(await RefusedAsync(small, HttpStatusCode.Conflict, "Championships.RequirementsNotMet"), "requirements")
            .ShouldBe(["FreePlayers", "RosterSize", "TeamRating"]);

        // A new team has a hidden rating of 1777 here. Nobody can tell from the answer.
        var hidden = await PostApplicationAsync(await _harness.TeamAsync(rating: null), id);
        ListOf(await RefusedAsync(hidden, HttpStatusCode.Conflict, "Championships.RequirementsNotMet"), "requirements").ShouldBe(["TeamRating"]);

        await ApplyAsync(await _harness.TeamAsync(rating: 1500), id);
    }

    [Fact]
    public async Task Applications_should_end_at_midnight_and_not_with_the_timer()
    {
        var id = await _harness.PublishedAsync();
        var (last, late) = (await _harness.TeamAsync(), await _harness.TeamAsync());
        var day = _harness.Today.AddDays(10);

        _harness.MoveTo(day, new TimeSpan(23, 59, 59));
        await ApplyAsync(last, id);
        _harness.MoveTo(day.AddDays(1));

        await ShouldFailAsync(await PostApplicationAsync(late, id), HttpStatusCode.Conflict, "Championships.RegistrationClosed");
    }

    [Fact]
    public async Task A_withdrawn_application_should_free_its_players()
    {
        var id = await _harness.PublishedAsync();
        var team = await _harness.TeamAsync();
        var rival = await _harness.TeamAsync(players: 1, shared: team.Players.Skip(1));
        var application = await ApplyAsync(team, id);
        var refused = await RefusedAsync(await PostApplicationAsync(rival, id), HttpStatusCode.Conflict, "Championships.RequirementsNotMet");
        ListOf(refused, "requirements").ShouldBe(["FreePlayers"]);

        await ShouldFailAsync(await WithdrawAsync(rival, id, application), HttpStatusCode.Forbidden, "Championships.NotCaptain");
        await ShouldFailAsync(await WithdrawAsync(team, id, Guid.NewGuid()), HttpStatusCode.NotFound, "Championships.ApplicationNotFound");
        (await WithdrawAsync(team, id, application)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await WithdrawAsync(team, id, application)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await ShouldFailAsync(await _harness.ApproveAsync(id, application), HttpStatusCode.Conflict, "Championships.ApplicationDecided");
        await ShouldFailAsync(await _harness.RejectAsync(id, application), HttpStatusCode.Conflict, "Championships.ApplicationDecided");
        var second = await ApplyAsync(rival, id);
        await _harness.ApproveAsync(id, second);
        await ShouldFailAsync(await WithdrawAsync(rival, id, second), HttpStatusCode.Conflict, "Championships.ApplicationDecided");
    }

    // ---- decisions ----

    [Fact]
    public async Task Places_should_be_taken_by_approvals_and_freed_by_a_rejection()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        var teams = await _harness.ApprovedAsync(id, 1300, null);
        var third = await _harness.TeamAsync();
        var fourth = await _harness.TeamAsync();
        var (a, b) = (await ApplyAsync(third, id), await ApplyAsync(fourth, id));
        (await _harness.ApproveAsync(id, a)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await ShouldFailAsync(await _harness.ApproveAsync(id, a), HttpStatusCode.Conflict, "Championships.ApplicationDecided");
        await ShouldFailAsync(await _harness.ApproveAsync(id, b), HttpStatusCode.Conflict, "Championships.Full");
        await ShouldFailAsync(await PostApplicationAsync(await _harness.TeamAsync(), id), HttpStatusCode.Conflict, "Championships.Full");
        (await _harness.StatusAsync(id)).ShouldBe("Registration");   // full, but not closed

        var first = IdOf((await ListAsync(id)).First());
        await ShouldFailAsync(await _harness.RejectAsync(id, first, "x"), HttpStatusCode.BadRequest, "Validation.Reason");
        (await _harness.RejectAsync(id, first, " Ödəniş edilməyib ")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.ApproveAsync(id, b)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var list = await ListAsync(id);
        list.Select(l => $"{TextOf(l, "status")} {TextOf(l, "place")}".Trim()).ShouldBe(["Approved 1", "Approved 2", "Approved 3", "Rejected"]);
        TextOf(list[0].GetProperty("team"), "name").ShouldBe(fourth.Name);   // the place of the rejected one
        TextOf(list[3].GetProperty("team"), "name").ShouldBe(teams[0].Name);
        (TextOf(list[3], "rejectReason"), TextOf(list[3], "rating")).ShouldBe(("Ödəniş edilməyib", "1300"));
        (TextOf(list[1], "rating"), list[1].GetProperty("isNew").GetBoolean()).ShouldBe((string.Empty, true));
        list[0].TryGetProperty("squad", out _).ShouldBeFalse();
        (await _harness.LogAsync(id)).ShouldBe(
            "DraftCreated Published ApplicationApproved ApplicationApproved ApplicationApproved ApplicationRejected ApplicationApproved");
        (await _harness.DetailsAsync(id, "ApplicationRejected")).ShouldBe("Ödəniş edilməyib");

        // The rejected team can try again, but only while a place is free.
        await ShouldFailAsync(await PostApplicationAsync(teams[0], id), HttpStatusCode.Conflict, "Championships.Full");
        await _harness.RejectAsync(id, a);
        await ApplyAsync(teams[0], id);
    }

    [Fact]
    public async Task Decisions_should_be_possible_after_the_registration_and_not_after_a_cancellation()
    {
        var id = await _harness.PublishedAsync();
        var (a, b) = (await ApplyAsync(await _harness.TeamAsync(), id), await ApplyAsync(await _harness.TeamAsync(), id));
        await JsonOf(await _harness.DoAsync(id, "close"));

        (await _harness.ApproveAsync(id, a)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await JsonOf(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }));

        await ShouldFailAsync(await _harness.ApproveAsync(id, b), HttpStatusCode.Conflict, "Championships.WrongStatus");
        await ShouldFailAsync(await _harness.RejectAsync(id, a), HttpStatusCode.Conflict, "Championships.WrongStatus");
        await ShouldFailAsync(
            await _harness.ApproveAsync(await _harness.PublishedAsync(), b), HttpStatusCode.NotFound, "Championships.ApplicationNotFound");
    }

    [Fact]
    public async Task The_admin_should_see_who_left_the_team_or_was_blocked_until_the_groups_are_formed()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        await _harness.ApprovedAsync(id, null, null);
        var team = await _harness.TeamAsync(players: 6);
        var application = await ApplyAsync(team, id);
        await _harness.ApproveAsync(id, application);
        (await ProblemsAsync(id, application)).ShouldBeEmpty();

        var (gone, blocked, unblocked) = (team.Players[2], team.Players[3], team.Players[4]);
        await _harness.LeaveTeamAsync(team, gone);
        await _harness.LeaveTeamAsync(team, team.Players[5]);   // was not in the squad
        await BlockAsync(blocked, until: null);
        await BlockAsync(unblocked, until: _harness.Clock.GetUtcNow().AddMinutes(-1));

        (await ProblemsAsync(id, application)).ShouldBe([$"{blocked} Blocked", $"{gone} LeftTeam"], ignoreOrder: true);
        var row = (await ListAsync(id)).Single(l => IdOf(l) == application);
        row.GetProperty("squadProblems").GetArrayLength().ShouldBe(2);
        var view = await _harness.ApplicationAsync(id, application);
        (TextOf(view, "status"), view.GetProperty("squad").GetArrayLength()).ShouldBe(("Approved", 5));   // nobody is removed
        view.TryGetProperty("row", out _).ShouldBeFalse();
        (TextOf(view.GetProperty("captain"), "id"), TextOf(view.GetProperty("captain"), "name"))
            .ShouldBe((team.CaptainId.ToString(), $"P{team.CaptainId:N}"[..12]));

        await JsonOf(await _harness.DoAsync(id, "close"));
        (await ProblemsAsync(id, application)).Count.ShouldBe(2);
        await JsonOf(await _harness.DoAsync(id, "groups"));
        (await ProblemsAsync(id, application)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_waiting_squad_with_somebody_who_left_should_not_be_approved()
    {
        var id = await _harness.PublishedAsync();
        var team = await _harness.TeamAsync(players: 6);
        var application = await ApplyAsync(team, id);
        await _harness.LeaveTeamAsync(team, team.Players[4]);

        (await ProblemsAsync(id, application)).ShouldBe([$"{team.Players[4]} LeftTeam"]);
        var refused = await RefusedAsync(await _harness.ApproveAsync(id, application), HttpStatusCode.Conflict, "Championships.NotInTeam");
        ListOf(refused, "players").ShouldBe([team.Players[4].ToString()]);

        await _harness.RejectAsync(id, application);
        (await ProblemsAsync(id, application)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_list_should_be_filtered_and_paged()
    {
        var id = await _harness.PublishedAsync();
        var waiting = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            waiting.Add(await ApplyAsync(await _harness.TeamAsync(), id));
            _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await _harness.ApproveAsync(id, waiting[2]);
        (await ListAsync(id)).Select(IdOf).ShouldBe([waiting[2], waiting[0], waiting[1]]);   // then the oldest first
        (await ListAsync(id, "?status=Waiting&pageSize=1&page=2")).Select(IdOf).ShouldBe([waiting[1]]);

        var url = $"{AdminUrl}/{id}/applications";
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{url}?status=waiting"), HttpStatusCode.BadRequest, "Validation.Status");
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{url}?page=0"), HttpStatusCode.BadRequest, "Validation.Page");
        await ShouldFailAsync(
            await _harness.Admin.GetAsync($"{AdminUrl}/{Guid.NewGuid()}/applications"), HttpStatusCode.NotFound, "Championships.NotFound");
        await ShouldFailAsync(
            await _harness.Admin.GetAsync($"{url}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "Championships.ApplicationNotFound");
    }

    // ---- what the database refuses ----

    [Fact]
    public async Task The_database_should_hold_the_places_and_the_squads_without_the_code()
    {
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        var shared = await _harness.TeamAsync(players: 5);
        await _harness.ApprovedAsync(id, 1300, 1300);
        await _harness.ApproveAsync(id, await ApplyAsync(shared, id));

        async Task<string?> ConstraintOf(string sql) =>
            (await Should.ThrowAsync<PostgresException>(() => _harness.ExecuteAsync(sql))).ConstraintName;
        string Insert(Guid application, int places, object place) => $"""
            INSERT INTO championships.applications (id, championship_id, championship_places, team_id, captain_id, applied_at, status, place, decided_at, decided_by)
            VALUES ('{application}', '{id}', {places}, gen_random_uuid(), gen_random_uuid(), now(), '{(place is 0 ? "Waiting" : "Approved")}',
                nullif({place}, 0), now(), gen_random_uuid())
            """;

        (await ConstraintOf(Insert(Guid.NewGuid(), 3, 3))).ShouldBe("ux_applications_place");
        (await ConstraintOf(Insert(Guid.NewGuid(), 3, 4))).ShouldBe("ck_place");
        (await ConstraintOf(Insert(Guid.NewGuid(), 4, 4))).ShouldBe("fk_applications_places");
        (await ConstraintOf($"UPDATE championships.championships SET places = 4 WHERE id = '{id}'")).ShouldBe("fk_applications_places");

        var waiting = Guid.NewGuid();
        await _harness.ExecuteAsync(Insert(waiting, 3, 0));
        (await ConstraintOf($"""
            INSERT INTO championships.squad_players (application_id, championship_id, player_id, is_released)
            VALUES ('{waiting}', '{id}', '{shared.Players[0]}', false)
            """)).ShouldBe("ux_squad_players_one_squad");
    }

    private async Task<List<JsonElement>> ListAsync(Guid id, string filter = "") =>
        [.. (await JsonOf(await _harness.Admin.GetAsync($"{AdminUrl}/{id}/applications{filter}"))).GetProperty("items").EnumerateArray()];

    private async Task<List<string>> ProblemsAsync(Guid id, Guid application) =>
        [.. (await _harness.ApplicationAsync(id, application)).GetProperty("squadProblems").EnumerateArray()
            .Select(p => $"{TextOf(p, "playerId")} {TextOf(p, "problem")}")];

    private Task BlockAsync(Guid userId, DateTimeOffset? until) => _harness.ExecuteAsync($"""
        INSERT INTO identity.users (id, phone, status, blocked_at, blocked_until, created_at, session_version)
        VALUES ('{userId}', '+99450{Random.Shared.Next(1_000_000, 9_999_999)}', 'Blocked', now(), {(until is null ? "null" : $"'{until:O}'")}, now(), 1)
        """);
}
