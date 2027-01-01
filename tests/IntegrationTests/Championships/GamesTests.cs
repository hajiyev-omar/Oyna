using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookings.Contracts;
using Common.Identity;
using Fields.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Wolverine;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>The games of a championship: hours, results, tables, the bracket and M-45.</summary>
[Collection(PostgresCollection.Name)]
public sealed class GamesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly (string, object?)[] PlayOff = [("system", "PlayOff"), ("places", 4)];

    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    /// <summary>On the first day of play it is noon.</summary>
    private DateTimeOffset At(int hours) => _harness.Clock.GetUtcNow().AddHours(hours);

    // ---- creating ----

    [Fact]
    public async Task Forming_the_groups_should_create_all_games_once()
    {
        var teams = await _harness.TeamsAsync(6);
        var id = await _harness.PublishedAsync();
        foreach (var team in teams)
        {
            await _harness.ApproveAsync(id, await ApplyAsync(team, id));
        }

        (await _harness.GamesAsync(id)).ShouldBeEmpty();
        await JsonOf(await _harness.DoAsync(id, "close"));
        await JsonOf(await _harness.DoAsync(id, "groups"));
        var games = await _harness.GamesAsync(id);
        await JsonOf(await _harness.DoAsync(id, "groups"));

        (await _harness.GamesAsync(id)).Select(IdOf).ShouldBe(games.Select(IdOf));
        games.Select(g => $"{TextOf(g, "stage")} {TextOf(g, "group")}{TextOf(g, "round")} {TeamsOf(g, teams)} {TextOf(g, "fromA")}-{TextOf(g, "fromB")}").ShouldBe(
        [
            "Group A1 4-5 -", "Group B1 3-6 -", "Group A2 1-5 -", "Group B2 2-6 -", "Group A3 1-4 -", "Group B3 2-3 -",
            "SemiFinal  ?-? A1-B2", "SemiFinal  ?-? B1-A2", "ThirdPlace  ?-? L7-L8", "Final  ?-? W7-W8",
        ]);
    }

    [Fact]
    public async Task Only_admins_should_change_games_and_a_draft_should_stay_hidden()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        var game = IdOf(await _harness.GameAsync(id, 1));
        var (player, url) = (teams[0].Captain, $"{AdminUrl}/{id}/games");

        (await player.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.PutAsJsonAsync($"{url}/{game}/slot", new { fieldId = Guid.NewGuid(), startsAt = At(1) })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.DeleteAsync($"{url}/{game}/slot")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.PutAsJsonAsync($"{url}/{game}/result", Score(1, 0))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.DeleteAsync($"{url}/{game}/result?resultNo=0")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await ShouldFailAsync(await player.GetAsync($"{Url}/{await _harness.DraftAsync()}/games"), HttpStatusCode.NotFound, "Championships.NotFound");
        await ShouldFailAsync(await _harness.PlanAsync(Guid.NewGuid(), game, Guid.NewGuid(), At(1)), HttpStatusCode.NotFound, "Championships.NotFound");

        // A game of another championship is no game of this one.
        var other = await _harness.PublishedAsync();
        await ShouldFailAsync(await _harness.PlanAsync(other, game, Guid.NewGuid(), At(1)), HttpStatusCode.NotFound, "Championships.GameNotFound");
        await ShouldFailAsync(await _harness.ClearAsync(other, game), HttpStatusCode.NotFound, "Championships.GameNotFound");
        await ShouldFailAsync(await _harness.ResultAsync(other, game, Score(1, 0)), HttpStatusCode.NotFound, "Championships.GameNotFound");
        await ShouldFailAsync(await _harness.RemoveResultAsync(other, game, 0), HttpStatusCode.NotFound, "Championships.GameNotFound");
    }

    // ---- hours ----

    [Fact]
    public async Task A_game_should_take_move_and_free_a_real_hour()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        var game = IdOf(await _harness.GameAsync(id, 1));
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());

        var asked = await _harness.PlanAsync(id, game, first, At(2));
        asked.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var answer = await JsonOf(asked);
        (answer.GetProperty("slot").ValueKind, TextOf(answer.GetProperty("pendingSlot"), "fieldId")).ShouldBe((JsonValueKind.Null, first.ToString()));
        var slot = (await _harness.SettledAsync(id, 1)).GetProperty("slot");
        (TextOf(slot, "complexName"), TextOf(slot, "fieldName")).ShouldBe(("Test Arena", "Meydança №1"));
        (await _harness.BookingsAsync(first)).ShouldBe("Championship Confirmed");
        await ShouldFailAsync(await HoldAsync(first, At(2)), HttpStatusCode.Conflict, "Bookings.SlotTaken");
        (await _harness.PlanAsync(id, game, first, At(2))).StatusCode.ShouldBe(HttpStatusCode.OK);

        await JsonOf(await _harness.PlanAsync(id, game, second, At(3)));
        TextOf((await _harness.SettledAsync(id, 1)).GetProperty("slot"), "fieldId").ShouldBe(second.ToString());
        (await _harness.BookingsAsync(first)).ShouldBe("Championship Cancelled");
        (await HoldAsync(first, At(2))).StatusCode.ShouldBe(HttpStatusCode.Created);

        await JsonOf(await _harness.ClearAsync(id, game));
        (await _harness.BookingsAsync(second, "Championship Cancelled")).ShouldBe("Championship Cancelled");
        await JsonOf(await _harness.ClearAsync(id, game));   // a repeat

        var day = $"{_harness.Today:yyyy-MM-dd}";
        (await _harness.DetailsAsync(id, "SlotChanged")).ShouldBe(
            $"game 1: - → {day} 14:00 Test Arena, Meydança №1|game 1: {day} 14:00 Test Arena, Meydança №1 → {day} 15:00 Test Arena, Meydança №1");
        (await _harness.DetailsAsync(id, "SlotCleared")).ShouldBe($"game 1: {day} 15:00 Test Arena, Meydança №1 → -");
        (await _harness.ScalarAsync<long>(
                $"SELECT count(*) FROM championships.admin_actions WHERE game_id = '{game}' AND admin_id = '{_harness.AdminId}'")).ShouldBe(3);
    }

    /// <summary>The complexes of a championship are its own, so one that is renamed is found by the complex.</summary>
    [Fact]
    public async Task Coming_games_should_follow_a_new_name_of_their_field_and_played_ones_should_not()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        var field = await _harness.PlannedAsync(id, 1, At(2));
        await JsonOf(await _harness.PlanAsync(id, 2, field, At(30)));
        await _harness.SettledAsync(id, 2);
        _harness.Clock.Advance(TimeSpan.FromHours(4));
        var card = (await _harness.Api.Fields.GetFieldCardAsync(field, CancellationToken.None))!;
        _harness.Api.Fields.Cards[field] = card with { Name = "Meydança №7", ComplexName = "Yeni Arena" };
        var renamed = new FieldDetailsChangedV1(Guid.NewGuid(), _harness.Clock.GetUtcNow(), 1, card.ComplexId, field);

        await _harness.Api.Services.GetRequiredService<IMessageBus>().InvokeAsync(renamed);
        await _harness.Api.Services.GetRequiredService<IMessageBus>().InvokeAsync(renamed);   // a repeat

        (await NamesAsync(1), await NamesAsync(2)).ShouldBe(("Test Arena, Meydança №1", "Yeni Arena, Meydança №7"));

        async Task<string> NamesAsync(int number)
        {
            var slot = (await _harness.GameAsync(id, number)).GetProperty("slot");
            return $"{TextOf(slot, "complexName")}, {TextOf(slot, "fieldName")}";
        }
    }

    [Fact]
    public async Task An_hour_of_a_player_should_be_refused_and_the_old_one_kept()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        var old = await _harness.PlannedAsync(id, 1, At(2));
        var busy = Guid.NewGuid();
        (await HoldAsync(busy, At(3))).StatusCode.ShouldBe(HttpStatusCode.Created);

        await ShouldFailAsync(await _harness.PlanAsync(id, 1, busy, At(3)), HttpStatusCode.Conflict, "Championships.SlotTaken");

        TextOf((await _harness.GameAsync(id, 1)).GetProperty("slot"), "fieldId").ShouldBe(old.ToString());
        (await _harness.BookingsAsync(old)).ShouldBe("Championship Confirmed");

        // Half an hour later on its own field: its own hour is not in the way.
        await JsonOf(await _harness.PlanAsync(id, 1, old, At(2).AddMinutes(30)));
        (await _harness.SettledAsync(id, 1)).GetProperty("slot").GetProperty("startsAt").GetDateTimeOffset().ShouldBe(At(2).AddMinutes(30));
    }

    [Fact]
    public async Task Late_answers_of_bookings_should_change_nothing()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        await _harness.PlannedAsync(id, 1, At(2));
        await _harness.PlannedAsync(id, 1, At(3));
        var game = await _harness.GameAsync(id, 1);
        var bus = _harness.Api.Services.GetRequiredService<IMessageBus>();

        for (var number = 1; number <= 3; number++)
        {
            await bus.InvokeAsync(new GameSlotRefusedV1(Guid.NewGuid(), At(0), number, IdOf(game), "SlotTaken"));
            await bus.InvokeAsync(new GameSlotTakenV1(Guid.NewGuid(), At(0), number, IdOf(game), Guid.NewGuid()));
        }

        await bus.InvokeAsync(new GameSlotTakenV1(Guid.NewGuid(), At(0), 1, Guid.NewGuid(), Guid.NewGuid()));   // no such game

        (await _harness.GameAsync(id, 1)).ToString().ShouldBe(game.ToString());
        (await _harness.LogAsync(id)).ShouldEndWith("GroupsFormed SlotChanged SlotChanged");
    }

    [Fact]
    public async Task The_owner_should_see_whose_game_it_is_and_not_cancel_it()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        var field = await _harness.PlannedAsync(id, 1, At(2));
        var (owner, complex) = (Guid.NewGuid(), new ComplexCard(Guid.NewGuid(), "Arena", "Küç. 1", [new ComplexField(field, "№1", "5x5", 1)]));
        _harness.Api.Fields.Owned[owner] = [complex];
        var client = _harness.Api.ClientFor(owner, Roles.Owner);
        var booking = await _harness.ScalarAsync<Guid>($"SELECT id FROM bookings.bookings WHERE field_id = '{field}'");

        var view = await JsonOf(await client.GetAsync($"/api/v1/owner/bookings/{booking}"));

        (TextOf(view, "kind"), TextOf(view, "canCancel")).ShouldBe(("Game", "False"));
        TextOf(view.GetProperty("game"), "championshipName").ShouldBe(
            await _harness.ScalarAsync<string>($"SELECT name_az FROM championships.championships WHERE id = '{id}'"));
        new[] { TextOf(view.GetProperty("game"), "teamA"), TextOf(view.GetProperty("game"), "teamB") }
            .ShouldAllBe(name => name.Length > 0);
        await ShouldFailAsync(
            await client.PostAsJsonAsync($"/api/v1/owner/bookings/{booking}/cancel", new { reason = "Closed for repair" }),
            HttpStatusCode.Conflict, "Bookings.ChampionshipGame");
    }

    [Fact]
    public async Task A_wrong_field_or_time_should_be_refused_at_once()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        var (field, fields) = (Guid.NewGuid(), _harness.Api.Fields);

        await ShouldBeBadAsync(At(2).AddMinutes(15), "InvalidStart");
        await ShouldBeBadAsync(At(0), "InvalidStart");
        await ShouldBeBadAsync(MidnightOf(_harness.Today.AddDays(8)), "OutsideDays");
        fields.Status = SlotQuoteStatus.OutsideOpeningHours;
        await ShouldBeBadAsync(At(2), "OutsideOpeningHours");
        fields.Status = SlotQuoteStatus.TooFarAhead;
        await ShouldBeBadAsync(At(2), "TooFarAhead");
        fields.Status = SlotQuoteStatus.Available;
        fields.Format = "7x7";
        await ShouldBeBadAsync(At(2), "FieldNotSuitable");
        fields.Format = "5x5";
        fields.Owned[Guid.NewGuid()] = [new ComplexCard(Guid.NewGuid(), "Other", "Other", [new ComplexField(field, "1", "5x5", 1)])];
        await ShouldBeBadAsync(At(2), "FieldNotSuitable");

        (await _harness.LogAsync(id)).ShouldEndWith("GroupsFormed");

        async Task ShouldBeBadAsync(DateTimeOffset at, string code) =>
            await ShouldFailAsync(await _harness.PlanAsync(id, 1, field, at), HttpStatusCode.BadRequest, $"Championships.{code}");
    }

    [Fact]
    public async Task A_team_should_not_play_in_two_championships_at_once()
    {
        var teams = await _harness.TeamsAsync(4);
        var (first, second) = (await _harness.FormedAsync(teams, PlayOff), await _harness.FormedAsync(teams, PlayOff));
        await _harness.StartAsync(first);
        await _harness.StartAsync(second);
        await _harness.PlannedAsync(first, 1, At(2));

        var busy = await RefusedAsync(
            await _harness.PlanAsync(second, 1, Guid.NewGuid(), At(2).AddMinutes(30)), HttpStatusCode.Conflict, "Championships.TeamBusy");
        ListOf(busy, "teams").ShouldBe([teams[0].Id.ToString(), teams[3].Id.ToString()], ignoreOrder: true);
        await _harness.PlannedAsync(second, 2, At(2));   // the other two teams
        await _harness.PlannedAsync(second, 1, At(3));
    }

    [Fact]
    public async Task A_team_that_goes_through_while_it_is_busy_elsewhere_should_cost_the_game_its_hour()
    {
        var teams = await _harness.TeamsAsync(4);
        var (first, second) = (await _harness.FormedAsync(teams, PlayOff), await _harness.FormedAsync(teams, PlayOff));
        await _harness.StartAsync(first);
        await _harness.StartAsync(second);
        await _harness.PlannedAsync(second, 1, At(10));   // team 1 is busy
        var final = await _harness.PlannedAsync(first, 4, At(10));

        await _harness.PlayedAsync(first, 1, 1, 0);

        var game = await _harness.GameAsync(first, 4);
        (TeamsOf(game, teams), TextOf(game, "slotProblem"), game.GetProperty("slot").ValueKind).ShouldBe(("1-?", "TeamBusy", JsonValueKind.Null));
        (await _harness.BookingsAsync(final, "Championship Cancelled")).ShouldBe("Championship Cancelled");
        (await _harness.LogAsync(first)).ShouldEndWith("ResultEntered SlotCleared");
    }

    [Fact]
    public async Task Days_should_not_leave_a_planned_game_outside()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        var last = _harness.Today.AddDays(7);
        await _harness.PlannedAsync(id, 1, MidnightOf(last).AddHours(20));

        var refused = await RefusedAsync(
            await _harness.ChangeAsync(id, ("endsOn", last.AddDays(-1))), HttpStatusCode.Conflict, "Championships.GamesOutside");
        ListOf(refused, "games").ShouldBe(["1"]);

        await JsonOf(await _harness.ChangeAsync(id, ("endsOn", last.AddDays(1))));
        await _harness.PlannedAsync(id, 2, MidnightOf(last.AddDays(1)).AddHours(20));
    }

    [Fact]
    public async Task A_cancellation_should_free_the_hours_to_come_and_keep_what_was_played()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        await _harness.PlayedAsync(id, 1, 2, 1);
        var second = await _harness.PlannedAsync(id, 2, At(1));
        var final = await _harness.PlannedAsync(id, 4, At(5));

        await JsonOf(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }));

        (await _harness.BookingsAsync(second, "Championship Cancelled")).ShouldBe("Championship Cancelled");
        (await _harness.BookingsAsync(final, "Championship Cancelled")).ShouldBe("Championship Cancelled");
        (await _harness.ScalarAsync<long>($"SELECT count(*) FROM championships.team_times WHERE championship_id = '{id}'")).ShouldBe(2);
        var view = await PlayerViewAsync(teams[0].Captain, id);
        view.GetProperty("games")[0].GetProperty("result").GetProperty("scoreA").GetInt32().ShouldBe(2);
        view.GetProperty("myNextGame").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _harness.LogAsync(id)).ShouldEndWith("Cancelled SlotCleared SlotCleared");
        await ShouldFailAsync(await _harness.PlanAsync(id, 2, second, At(1)), HttpStatusCode.Conflict, "Championships.WrongStatus");
        await ShouldFailAsync(await _harness.ResultAsync(id, 1, Score(1, 1, 1)), HttpStatusCode.Conflict, "Championships.WrongStatus");
    }

    // ---- results ----

    [Fact]
    public async Task A_championship_should_be_played_to_its_winner()
    {
        var teams = await _harness.TeamsAsync(6);
        var id = await _harness.RunningAsync(teams);
        foreach (var number in Enumerable.Range(1, 6))
        {
            await _harness.PlayedAsync(id, number, 1, 0);   // the stronger team is always the first
        }

        (TeamsOf(await _harness.GameAsync(id, 7), teams), TeamsOf(await _harness.GameAsync(id, 8), teams)).ShouldBe(("1-3", "2-4"));
        await _harness.PlayedAsync(id, 7, 1, 0);
        await _harness.PlayedAsync(id, 8, 0, 1);
        await _harness.PlayedAsync(id, 9, 3, 2);
        (await _harness.StatusAsync(id)).ShouldBe("Running");
        PlaceOf(await CardAsync("Active"), "winner").ShouldBe(string.Empty);

        await _harness.PlannedAsync(id, 10, At(1));
        _harness.Clock.Advance(TimeSpan.FromHours(1));
        await JsonOf(await _harness.ResultAsync(id, 10, Score(2, 2, penaltiesA: 3, penaltiesB: 4)));

        (await _harness.StatusAsync(id)).ShouldBe("Finished");
        foreach (var card in new[] { await CardAsync("Past"), await JsonOf(await teams[0].Captain.GetAsync($"{Url}/{id}")) })
        {
            new[] { PlaceOf(card, "winner"), PlaceOf(card, "second"), PlaceOf(card, "third") }
                .ShouldBe([teams[3].Name, teams[0].Name, teams[2].Name]);
        }

        // Correcting the final changes the winner; nothing can be removed any more.
        var final = await _harness.GameAsync(id, 10);
        await ShouldFailAsync(await _harness.RemoveResultAsync(id, IdOf(final), 1), HttpStatusCode.Conflict, "Championships.WrongStatus");
        await JsonOf(await _harness.ResultAsync(id, IdOf(final), Score(3, 2, resultNo: 1)));
        PlaceOf(await CardAsync("Past"), "winner").ShouldBe(teams[0].Name);
        (await _harness.LogAsync(id)).ShouldEndWith("Finished ResultEntered ResultCorrected");
        (await _harness.DetailsAsync(id, "ResultCorrected")).ShouldBe("game 10: 2:2 (pen. 3:4) → 3:2");

        async Task<JsonElement> CardAsync(string tab) =>
            (await JsonOf(await teams[0].Captain.GetAsync($"{Url}?tab={tab}&pageSize=50"))).GetProperty("items").EnumerateArray().Single(c => IdOf(c) == id);

        static string PlaceOf(JsonElement card, string place) =>
            card.GetProperty(place) is { ValueKind: JsonValueKind.Object } team ? TextOf(team, "name") : string.Empty;
    }

    [Fact]
    public async Task Every_change_of_a_result_should_be_a_line_with_the_old_and_the_new_score()
    {
        var teams = await _harness.TeamsAsync(3);
        var id = await _harness.RunningAsync(teams, ("system", "League"), ("places", 3));
        var player = teams[1].Players[2];
        await _harness.PlayedAsync(id, 1, 3, 1);   // 2-3
        var game = IdOf(await _harness.GameAsync(id, 1));

        await JsonOf(await _harness.ResultAsync(id, game, Score(4, 1, 1, goals: (player, 2))));
        await JsonOf(await _harness.ResultAsync(id, game, Score(4, 1, 1, goals: (player, 2))));   // a repeat: no line
        await JsonOf(await _harness.ResultAsync(id, game, Score(4, 1, 2, goals: (player, 3))));
        await JsonOf(await _harness.ResultAsync(id, game, Defeat(teams[1], 3)));
        await JsonOf(await _harness.RemoveResultAsync(id, game, 4));
        await JsonOf(await _harness.RemoveResultAsync(id, game, 4));   // nothing is there any more

        (await _harness.LogAsync(id)).ShouldEndWith("SlotChanged ResultEntered ResultCorrected ResultCorrected ResultCorrected ResultRemoved");
        (await _harness.DetailsAsync(id, "ResultEntered")).ShouldBe("game 1: - → 3:1");
        (await _harness.DetailsAsync(id, "ResultCorrected")).Split('|').ShouldBe(
        [
            $"game 1: 3:1 → 4:1\ngoals: - → {player} × 2",
            $"game 1: 4:1 → 4:1\ngoals: {player} × 2 → {player} × 3",
            $"game 1: 4:1 → 0:3 technical\ngoals: {player} × 3 → -",
        ]);
        (await _harness.DetailsAsync(id, "ResultRemoved")).ShouldBe("game 1: 0:3 technical → -");
        (await _harness.ScalarAsync<long>(
                $"SELECT count(*) FROM championships.admin_actions WHERE game_id = '{game}' AND admin_id = '{_harness.AdminId}'")).ShouldBe(6);
        (await _harness.ScalarAsync<long>($"SELECT count(*) FROM championships.goals WHERE game_id = '{game}'")).ShouldBe(0);
    }

    [Fact]
    public async Task A_correction_should_be_refused_after_the_next_game_was_played()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        await _harness.PlayedAsync(id, 1, 1, 0);
        await _harness.PlayedAsync(id, 2, 1, 0);
        await _harness.PlayedAsync(id, 3, 1, 0);
        var before = (await _harness.GamesAsync(id)).Select(g => g.ToString()).ToList();

        var refused = await RefusedAsync(
            await _harness.ResultAsync(id, 1, Score(0, 1, 1)), HttpStatusCode.Conflict, "Championships.NextGamePlayed");

        ListOf(refused, "games").ShouldBe(["3"]);
        (await _harness.GamesAsync(id)).Select(g => g.ToString()).ShouldBe(before);
        (await _harness.LogAsync(id)).ShouldEndWith("ResultEntered SlotChanged ResultEntered SlotChanged ResultEntered");
    }

    [Fact]
    public async Task A_technical_defeat_should_free_the_hour()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        var field = await _harness.PlannedAsync(id, 1, At(3));

        var game = await JsonOf(await _harness.ResultAsync(id, 1, Defeat(teams[0])));

        var result = game.GetProperty("result");
        (TextOf(result, "kind"), TextOf(result, "scoreA"), TextOf(result, "scoreB"), TextOf(result, "winnerTeamId"))
            .ShouldBe(("Technical", "0", "3", teams[3].Id.ToString()));
        (await _harness.BookingsAsync(field, "Championship Cancelled")).ShouldBe("Championship Cancelled");
        await ShouldFailAsync(await _harness.PlanAsync(id, 1, field, At(3)), HttpStatusCode.Conflict, "Championships.HasResult");
        (await _harness.LogAsync(id)).ShouldEndWith("SlotChanged ResultEntered SlotCleared");
    }

    [Fact]
    public async Task A_result_should_have_the_right_shape()
    {
        var teams = await _harness.TeamsAsync(4);
        var id = await _harness.RunningAsync(teams, PlayOff);
        await _harness.PlannedAsync(id, 1, At(1));
        await ShouldFailAsync(await _harness.ResultAsync(id, 1, Score(1, 0)), HttpStatusCode.Conflict, "Championships.GameNotStarted");
        await ShouldFailAsync(await _harness.ResultAsync(id, 4, Defeat(teams[0])), HttpStatusCode.Conflict, "Championships.TeamsUnknown");
        _harness.Clock.Advance(TimeSpan.FromHours(1));
        var player = teams[0].Players[1];

        await ShouldBeBadAsync(new { resultNo = 0, kind = "Draw" }, "Validation.Kind");
        await ShouldBeBadAsync(new { resultNo = 0, kind = "1", scoreA = 1, scoreB = 0 }, "Validation.Kind");
        await ShouldBeBadAsync(new { resultNo = 0, kind = "Played", scoreA = 1 }, "Validation.ScoreB");
        await ShouldBeBadAsync(Score(100, 0), "Validation.ScoreA");
        await ShouldBeBadAsync(Score(1, 0, goals: (player, 0)), "Validation.Goals");
        await ShouldBeBadAsync(Score(3, 0, goals: [(player, 1), (player, 1)]), "Validation.Goals");
        await ShouldBeBadAsync(new { resultNo = 0, kind = "Played", scoreA = 1, scoreB = 0, goals = new object?[] { null } }, "Validation.Goals");
        await ShouldBeBadAsync(new { resultNo = 0, kind = "Technical" }, "Validation.LoserTeamId");
        await ShouldBeBadAsync(new { resultNo = 0, kind = "Technical", scoreA = 3, loserTeamId = teams[0].Id }, "Validation.ScoreA");
        await ShouldBeBadAsync(Defeat(teams[1]), "Validation.LoserTeamId");
        await ShouldBeBadAsync(Score(1, 1), "Championships.PenaltiesNeeded");
        await ShouldBeBadAsync(Score(1, 0, 0, 3, 2), "Championships.PenaltiesNotAllowed");
        var problem = await RefusedAsync(
            await _harness.ResultAsync(id, 1, Score(1, 0, goals: (player, 2))), HttpStatusCode.BadRequest, "Championships.GoalsNotFit");
        ListOf(problem, "players").ShouldBe([player.ToString()]);
        (await _harness.LogAsync(id)).ShouldEndWith("GroupsFormed SlotChanged");

        async Task ShouldBeBadAsync(object result, string code) =>
            await ShouldFailAsync(await _harness.ResultAsync(id, 1, result), HttpStatusCode.BadRequest, code);
    }

    // ---- M-45 ----

    [Fact]
    public async Task A_player_should_see_tables_games_goals_and_the_next_game()
    {
        var teams = await _harness.TeamsAsync(3);
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        var (captain, star) = (teams[1].Captain, teams[1].Players[1]);
        var empty = await PlayerViewAsync(captain, id);
        (empty.GetProperty("groups").GetArrayLength(), empty.GetProperty("games").GetArrayLength(), empty.GetProperty("scorers").GetArrayLength())
            .ShouldBe((0, 0, 0));

        id = await _harness.RunningAsync(teams, ("system", "League"), ("places", 3));   // 2-3, 1-3, 1-2
        await MyNextShouldBeAsync(1);   // no time yet: the first by number
        await _harness.PlannedAsync(id, 3, At(5));
        await MyNextShouldBeAsync(3);
        await _harness.PlannedAsync(id, 1, At(1));
        await MyNextShouldBeAsync(1);

        _harness.Clock.Advance(TimeSpan.FromMinutes(90));
        await MyNextShouldBeAsync(1);
        (await PlayerViewAsync(captain, id)).GetProperty("games")[0].GetProperty("isLive").GetBoolean().ShouldBeTrue();
        await JsonOf(await _harness.ResultAsync(id, 1, Score(3, 1, goals: [(star, 2), (teams[2].Players[0], 1)])));
        await MyNextShouldBeAsync(3);

        var view = await PlayerViewAsync(_harness.Api.ClientFor(Guid.NewGuid(), Roles.Player), id);
        view.GetProperty("myNextGame").ValueKind.ShouldBe(JsonValueKind.Null);
        view.GetProperty("serverTime").GetDateTimeOffset().ShouldBe(_harness.Clock.GetUtcNow());
        var table = view.GetProperty("groups").EnumerateArray().ShouldHaveSingleItem();
        TextOf(table, "name").ShouldBe("A");
        table.GetProperty("rows").EnumerateArray()
            .Select(r => $"{TextOf(r, "place")} {TextOf(r.GetProperty("team"), "name")} {TextOf(r, "played")} {TextOf(r, "wins")} {TextOf(r, "draws")} "
                + $"{TextOf(r, "losses")} {TextOf(r, "goalsFor")}:{TextOf(r, "goalsAgainst")} {TextOf(r, "points")}")
            .ShouldBe([$"1 {teams[1].Name} 1 1 0 0 3:1 3", $"2 {teams[0].Name} 0 0 0 0 0:0 0", $"3 {teams[2].Name} 1 0 0 1 1:3 0"]);
        view.GetProperty("scorers").EnumerateArray()
            .Select(s => $"{TextOf(s, "playerId")} {TextOf(s.GetProperty("team"), "id")} {TextOf(s, "goals")}")
            .ShouldBe([$"{star} {teams[1].Id} 2", $"{teams[2].Players[0]} {teams[2].Id} 1"]);
        view.GetProperty("games")[0].TryGetProperty("resultNo", out _).ShouldBeFalse("only the admin needs it");

        // Without a result the game is not the next one when its hour is over.
        await _harness.PlannedAsync(id, 2, At(1));
        _harness.Clock.Advance(TimeSpan.FromHours(2));
        var third = await PlayerViewAsync(teams[2].Captain, id);
        third.GetProperty("myNextGame").ValueKind.ShouldBe(JsonValueKind.Null);

        async Task MyNextShouldBeAsync(int number)
        {
            // A player of the squad and the captain, who is in it too.
            foreach (var client in new[] { captain, _harness.Api.ClientFor(star, Roles.Player) })
            {
                var next = await PlayerViewAsync(client, id);
                (TextOf(next.GetProperty("myNextGame"), "gameId"), TextOf(next.GetProperty("myNextGame"), "teamId"))
                    .ShouldBe((TextOf(next.GetProperty("games")[number - 1], "id"), teams[1].Id.ToString()));
            }
        }
    }

    [Fact]
    public async Task A_captain_who_is_not_in_the_squad_should_see_the_next_game()
    {
        var captain = await _harness.TeamAsync(players: 6, rating: 1500);
        TestTeam[] teams = [captain, await _harness.TeamAsync(), await _harness.TeamAsync()];
        var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
        foreach (var team in teams)
        {
            await _harness.ApproveAsync(id, await ApplyAsync(team, id, team == captain ? team.Players.Skip(1) : null));
        }

        await JsonOf(await _harness.DoAsync(id, "close"));
        await JsonOf(await _harness.DoAsync(id, "groups"));

        TextOf((await PlayerViewAsync(captain.Captain, id)).GetProperty("myNextGame"), "teamId").ShouldBe(captain.Id.ToString());
    }

    private Task<HttpResponseMessage> HoldAsync(Guid field, DateTimeOffset at) =>
        _harness.Api.ClientFor(Guid.NewGuid(), Roles.Player).PostAsJsonAsync(
            Holds, new { requestId = Guid.NewGuid(), fieldId = field, startsAt = at, endsAt = at.AddHours(1) });
}
