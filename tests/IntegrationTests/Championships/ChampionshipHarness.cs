using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Championships;
using Common.Identity;
using IntegrationTests.Bookings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Wolverine;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

internal sealed record TestTeam(Guid Id, string Name, IReadOnlyList<Guid> Players, HttpClient Captain)
{
    public Guid CaptainId => Players[0];
}

/// <summary>
/// The real Api on a fake clock that starts at noon in Baku. Timers never fire by themselves: Wolverine waits for the real clock, and
/// tests send the messages.
/// </summary>
internal sealed class ChampionshipHarness : IAsyncDisposable
{
    public const string Url = "/api/v1/championships";
    public const string AdminUrl = "/api/v1/admin/championships";

    /// <summary>Days of its own for every test: the lists are shared.</summary>
    private static int _days;

    private readonly PostgresFixture _postgres;

    public ChampionshipHarness(PostgresFixture postgres)
    {
        _postgres = postgres;
        Clock = new(new DateTimeOffset(2041, 1, 1, 8, 0, 0, TimeSpan.Zero).AddDays(100 * Interlocked.Increment(ref _days)));
        Api = new ApiFactory(postgres, new() { ["RateLimiting:TeamRequestsPerMinute"] = "100000" }, clock: Clock);
        Admin = Api.ClientFor(AdminId, Roles.Admin);
    }

    public FakeTimeProvider Clock { get; }

    public ApiFactory Api { get; }

    public Guid AdminId { get; } = Guid.NewGuid();

    public HttpClient Admin { get; }

    /// <summary>The Baku day of the clock.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().AddHours(4).DateTime);

    public async ValueTask DisposeAsync()
    {
        var errors = Api.Errors.ToArray();
        await Api.DisposeAsync();
        errors.ShouldBeEmpty("unexpected exceptions behind a 500");
    }

    // ---- drafts and publishing ----

    /// <summary>
    /// Everything a published championship needs: registration for 10 days, 20 days until the start, a week of play. Values of
    /// <paramref name="change"/> replace these.
    /// </summary>
    public Dictionary<string, object?> Form(params (string Name, object? Value)[] change)
    {
        var form = new Dictionary<string, object?>
        {
            ["name"] = new { az = "Qış Kuboku", ru = "Зимний кубок", en = "Winter Cup" },
            ["format"] = "5x5",
            ["system"] = "GroupsPlayOff",
            ["places"] = 8,
            ["startsOn"] = Today.AddDays(20),
            ["endsOn"] = Today.AddDays(27),
            ["registrationUntil"] = Today.AddDays(10),
            ["squadSize"] = 5,
            ["complexIds"] = new[] { Api.Fields.Complex.Id },
            ["corporateOnly"] = false,
            ["minTeamRating"] = null,
            ["entryFeeMinor"] = 4000,
            ["prizesMinor"] = new { first = 80000, second = 30000, third = (int?)null },
        };
        foreach (var (name, value) in change)
        {
            form[name] = value;
        }

        return form;
    }

    public Task<HttpResponseMessage> PostDraftAsync(Dictionary<string, object?> form, Guid? requestId = null) =>
        Admin.PostAsJsonAsync(AdminUrl, new Dictionary<string, object?>(form) { ["requestId"] = requestId ?? Guid.NewGuid() });

    public async Task<Guid> DraftAsync(params (string Name, object? Value)[] change) =>
        IdOf(await JsonOf(await PostDraftAsync(Form(change))));

    public Task<HttpResponseMessage> PutAsync(Guid id, int version, Dictionary<string, object?> form) =>
        Admin.PutAsJsonAsync($"{AdminUrl}/{id}", new Dictionary<string, object?>(form) { ["version"] = version });

    /// <summary>Saves the form of <see cref="Form"/> with these values over what is there now.</summary>
    public async Task<HttpResponseMessage> ChangeAsync(Guid id, params (string Name, object? Value)[] change)
    {
        var now = await AdminViewAsync(id);
        var form = now.GetProperty("form").EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        foreach (var (name, value) in change)
        {
            form[name] = value;
        }

        return await PutAsync(id, now.GetProperty("version").GetInt32(), form);
    }

    /// <summary>With an empty body when the action needs none.</summary>
    public Task<HttpResponseMessage> DoAsync(Guid id, string action, object? body = null) =>
        Admin.PostAsync($"{AdminUrl}/{id}/{action}", body is null ? null : JsonContent.Create(body));

    public async Task<HttpResponseMessage> PublishAsync(Guid id) =>
        await DoAsync(id, "publish", new { version = (await AdminViewAsync(id)).GetProperty("version").GetInt32() });

    public async Task<Guid> PublishedAsync(params (string Name, object? Value)[] change)
    {
        var id = await DraftAsync(change);
        await JsonOf(await PublishAsync(id));
        return id;
    }

    public async Task<JsonElement> AdminViewAsync(Guid id) => await JsonOf(await Admin.GetAsync($"{AdminUrl}/{id}"));

    public async Task<string> StatusAsync(Guid id) => TextOf(await AdminViewAsync(id), "status");

    // ---- teams ----

    /// <param name="rating">Null is a new team.</param>
    /// <param name="shared">Players who are also in another team.</param>
    public async Task<TestTeam> TeamAsync(int players = 5, int? rating = null, IEnumerable<Guid>? shared = null)
    {
        var id = Guid.NewGuid();
        Guid[] own = [.. Enumerable.Range(0, players).Select(_ => Guid.NewGuid())];
        Guid[] all = [.. own, .. shared ?? []];
        var teamName = $"T{id:N}"[..20];
        await ExecuteAsync($"""
            INSERT INTO teams.teams (id, name, name_key, district, format, join_policy, rating, rated_matches, created_by, request_id, request_hash, created_at)
            VALUES ('{id}', '{teamName}', '{id:N}', 'Yasamal', '5x5', 'ByRequest', {rating ?? 1777}, {(rating is null ? 4 : 5)}, '{all[0]}', '{id}', '\x00', now())
            """);
        for (var i = 0; i < all.Length; i++)
        {
            await ExecuteAsync($"""
                INSERT INTO teams.members (team_id, player_id, place, role, joined_at)
                VALUES ('{id}', '{all[i]}', {i + 1}, '{(i == 0 ? "Captain" : i == 1 ? "Deputy" : "Player")}', now() + interval '{i} seconds')
                """);
        }

        foreach (var player in own)
        {
            var name = $"P{player:N}"[..12];
            await ExecuteAsync($"""
                INSERT INTO players.players (id, name, name_search, position, district, experience, rating, rated_matches, selfie_status, created_at)
                VALUES ('{player}', '{name}', '{name.ToLowerInvariant()}', 'Forward', 'Yasamal', 'Regular', 1500, 10, 'None', now())
                """);
        }

        return new TestTeam(id, teamName, all, Api.ClientFor(all[0], Roles.Player));
    }

    public Task LeaveTeamAsync(TestTeam team, Guid playerId) =>
        ExecuteAsync($"DELETE FROM teams.members WHERE team_id = '{team.Id}' AND player_id = '{playerId}'");

    // ---- applications ----

    /// <summary>With the first five of the team, unless <paramref name="players"/> are given.</summary>
    public static Task<HttpResponseMessage> PostApplicationAsync(
        TestTeam team, Guid championshipId, IEnumerable<Guid>? players = null, Guid? requestId = null, HttpClient? by = null) =>
        (by ?? team.Captain).PostAsJsonAsync($"{Url}/{championshipId}/applications", new
        {
            requestId = requestId ?? Guid.NewGuid(), teamId = team.Id, playerIds = players ?? team.Players.Take(5),
        });

    public static async Task<Guid> ApplyAsync(TestTeam team, Guid championshipId, IEnumerable<Guid>? players = null) =>
        IdOf(await JsonOf(await PostApplicationAsync(team, championshipId, players)));

    public Task<HttpResponseMessage> ApproveAsync(Guid championshipId, Guid applicationId) =>
        DoAsync(championshipId, $"applications/{applicationId}/approve");

    public Task<HttpResponseMessage> RejectAsync(Guid championshipId, Guid applicationId, string reason = "Heyət uyğun deyil") =>
        DoAsync(championshipId, $"applications/{applicationId}/reject", new { reason });

    public static Task<HttpResponseMessage> WithdrawAsync(TestTeam team, Guid championshipId, Guid applicationId) =>
        team.Captain.PostAsync($"{Url}/{championshipId}/applications/{applicationId}/withdraw", null);

    public async Task<JsonElement> ApplicationAsync(Guid championshipId, Guid applicationId) =>
        await JsonOf(await Admin.GetAsync($"{AdminUrl}/{championshipId}/applications/{applicationId}"));

    /// <summary>Teams with places, one for every rating.</summary>
    public async Task<List<TestTeam>> ApprovedAsync(Guid championshipId, params int?[] ratings)
    {
        var teams = new List<TestTeam>();
        foreach (var rating in ratings)
        {
            teams.Add(await TeamAsync(rating: rating));
            var approved = await ApproveAsync(championshipId, await ApplyAsync(teams[^1], championshipId));
            (await CodeOf(approved)).ShouldBe("NoContent");
        }

        return teams;
    }

    // ---- games ----

    /// <summary>With formed groups on the first day, at noon. Team 1 is the strongest.</summary>
    public async Task<Guid> RunningAsync(IReadOnlyList<TestTeam> teams, params (string Name, object? Value)[] change)
    {
        var id = await FormedAsync(teams, change);
        await StartAsync(id);
        return id;
    }

    public async Task StartAsync(Guid id)
    {
        MoveTo(DateOnly.Parse(TextOf((await AdminViewAsync(id)).GetProperty("form"), "startsOn")), TimeSpan.FromHours(12));
        await TimerAsync(id);
    }

    public async Task<Guid> FormedAsync(IReadOnlyList<TestTeam> teams, params (string Name, object? Value)[] change)
    {
        var id = await PublishedAsync(change);
        foreach (var team in teams)
        {
            (await CodeOf(await ApproveAsync(id, await ApplyAsync(team, id)))).ShouldBe("NoContent");
        }

        await JsonOf(await DoAsync(id, "close"));
        await JsonOf(await DoAsync(id, "groups"));
        return id;
    }

    public async Task<List<TestTeam>> TeamsAsync(int count)
    {
        var teams = new List<TestTeam>();
        for (var i = 0; i < count; i++)
        {
            teams.Add(await TeamAsync(rating: 2000 - (100 * i)));
        }

        return teams;
    }

    /// <summary>By number, for the admin.</summary>
    public async Task<List<JsonElement>> GamesAsync(Guid id) =>
        [.. (await JsonOf(await Admin.GetAsync($"{AdminUrl}/{id}/games"))).GetProperty("games").EnumerateArray()];

    public async Task<JsonElement> GameAsync(Guid id, int number) => (await GamesAsync(id))[number - 1];

    public async Task<HttpResponseMessage> PlanAsync(Guid id, int number, Guid fieldId, DateTimeOffset at) =>
        await PlanAsync(id, IdOf(await GameAsync(id, number)), fieldId, at);

    public Task<HttpResponseMessage> PlanAsync(Guid id, Guid gameId, Guid fieldId, DateTimeOffset at) =>
        Admin.PutAsJsonAsync($"{AdminUrl}/{id}/games/{gameId}/slot", new { fieldId, startsAt = at });

    public Task<HttpResponseMessage> ClearAsync(Guid id, Guid gameId) => Admin.DeleteAsync($"{AdminUrl}/{id}/games/{gameId}/slot");

    /// <summary>Waits for the answer of Bookings.</summary>
    public async Task<JsonElement> SettledAsync(Guid id, int number)
    {
        for (var i = 0; ; i++)
        {
            var game = await GameAsync(id, number);
            if (game.GetProperty("pendingSlot").ValueKind == JsonValueKind.Null)
            {
                return game;
            }

            i.ShouldBeLessThan(400, "Bookings has not answered");
            await Task.Delay(25);
        }
    }

    /// <summary>Gives the game a free field and waits until it has the hour.</summary>
    public async Task<Guid> PlannedAsync(Guid id, int number, DateTimeOffset at)
    {
        var field = Guid.NewGuid();
        var response = await PlanAsync(id, number, field, at);
        (await CodeOf(response)).ShouldBe("Accepted");
        (await SettledAsync(id, number)).GetProperty("slot").GetProperty("startsAt").GetDateTimeOffset().ShouldBe(at);
        return field;
    }

    public static object Score(int a, int b, int resultNo = 0, int? penaltiesA = null, int? penaltiesB = null, params (Guid Player, int Count)[] goals) => new
    {
        resultNo, kind = "Played", scoreA = a, scoreB = b, penaltiesA, penaltiesB, goals = goals.Select(g => new { playerId = g.Player, count = g.Count }),
    };

    public static object Defeat(TestTeam loser, int resultNo = 0) => new { resultNo, kind = "Technical", loserTeamId = loser.Id };

    public async Task<HttpResponseMessage> ResultAsync(Guid id, int number, object result) =>
        await ResultAsync(id, IdOf(await GameAsync(id, number)), result);

    public Task<HttpResponseMessage> ResultAsync(Guid id, Guid gameId, object result) =>
        Admin.PutAsJsonAsync($"{AdminUrl}/{id}/games/{gameId}/result", result);

    public Task<HttpResponseMessage> RemoveResultAsync(Guid id, Guid gameId, int resultNo) =>
        Admin.DeleteAsync($"{AdminUrl}/{id}/games/{gameId}/result?resultNo={resultNo}");

    /// <summary>Plans the game for the next hour, waits until it is over and enters the score.</summary>
    public async Task<JsonElement> PlayedAsync(Guid id, int number, int a, int b)
    {
        var start = Clock.GetUtcNow().AddMinutes(30);
        await PlannedAsync(id, number, new DateTimeOffset(start.Ticks - (start.Ticks % TimeSpan.FromMinutes(30).Ticks), TimeSpan.Zero));
        Clock.Advance(TimeSpan.FromMinutes(90));
        return await JsonOf(await ResultAsync(id, number, Score(a, b)));
    }

    public static async Task<JsonElement> PlayerViewAsync(HttpClient player, Guid id) =>
        await JsonOf(await player.GetAsync($"{Url}/{id}/games"));

    /// <summary>What holds the hours of a field: "Championship Confirmed".</summary>
    public Task<string> BookingsAsync(Guid fieldId) => ScalarAsync<string>(
        $"SELECT coalesce(string_agg(kind || ' ' || status, ', ' ORDER BY created_at, status), '') FROM bookings.bookings WHERE field_id = '{fieldId}'");

    public async Task<string> BookingsAsync(Guid fieldId, string expected)
    {
        for (var i = 0; i < 400 && await BookingsAsync(fieldId) != expected; i++)
        {
            await Task.Delay(25);
        }

        return await BookingsAsync(fieldId);
    }

    /// <summary>The names of the two teams, as numbers in this list from 1.</summary>
    public static string TeamsOf(JsonElement game, IReadOnlyList<TestTeam> teams) => $"{NumberOf(game, "teamA", teams)}-{NumberOf(game, "teamB", teams)}";

    private static string NumberOf(JsonElement game, string side, IReadOnlyList<TestTeam> teams) =>
        game.GetProperty(side) is { ValueKind: JsonValueKind.Object } team
            ? (teams.ToList().FindIndex(t => t.Id == IdOf(team)) + 1).ToString()
            : "?";

    // ---- time ----

    /// <summary>Handles the timer now, through Wolverine and Api's handler.</summary>
    public Task TimerAsync(Guid id) =>
        Api.Services.GetRequiredService<IMessageBus>().InvokeAsync(new ChampionshipsModule.DateReached(id));

    /// <summary>The timer runs a minute after this Baku midnight.</summary>
    public async Task TimerAtAsync(Guid id, DateOnly day)
    {
        MoveTo(day, TimeSpan.FromSeconds(60));
        await TimerAsync(id);
    }

    public void MoveTo(DateOnly day, TimeSpan time = default) => Clock.SetUtcNow(MidnightOf(day) + time);

    public static DateTimeOffset MidnightOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(4)).ToUniversalTime();

    /// <summary>When the stored timers of a championship run, the first one first.</summary>
    public async Task<List<DateTimeOffset>> TimersAsync(Guid id)
    {
        var times = new List<DateTimeOffset>();
        await using var command = _postgres.DataSource.CreateCommand($"""
            SELECT execution_time FROM wolverine.wolverine_incoming_envelopes
            WHERE message_type LIKE '%DateReached%' AND status = 'Scheduled' AND position(convert_to('{id}', 'UTF8') in body) > 0
            ORDER BY execution_time
            """);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            times.Add(reader.GetFieldValue<DateTimeOffset>(0));
        }

        return times;
    }

    // ---- database ----

    public async Task ExecuteAsync(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// The actions of a championship by transaction, because the clock stands still and a later row can be on an earlier page. Lines of
    /// one transaction come by name.
    /// </summary>
    public Task<string> LogAsync(Guid id) => ScalarAsync<string>(
        $"SELECT coalesce(string_agg(action, ' ' ORDER BY xmin::text::bigint, action), '') FROM championships.admin_actions WHERE championship_id = '{id}'");

    public Task<string> DetailsAsync(Guid id, string action) => ScalarAsync<string>(
        $"SELECT string_agg(coalesce(reason, details), '|' ORDER BY xmin::text::bigint, details) FROM championships.admin_actions WHERE championship_id = '{id}' AND action = '{action}'");

    public static Guid IdOf(JsonElement json) => json.GetProperty("id").GetGuid();

    /// <summary>The error in full, to look at its details.</summary>
    public static async Task<JsonElement> RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        (response.StatusCode, TextOf(problem, "code")).ShouldBe((status, code));
        return problem;
    }

    /// <summary>The names or ids in a list of the error.</summary>
    public static string[] ListOf(JsonElement problem, string property) =>
        [.. problem.GetProperty(property).EnumerateArray().Select(e => e.ToString())];
}
