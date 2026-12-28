using System.Net.Http.Json;
using System.Text.Json;
using Api.Database;
using Common.Identity;
using Common.Text;
using IntegrationTests.Bookings;
using IntegrationTests.Fields;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>
/// The --seed step for the games: the state that is shown live, on any day, and the repair of championships from before there were games.
/// Each test has a database of its own, because the other seed tests live on the real day.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ChampionshipSeedTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    /// <summary>Running with groups and without games, or finished without a winner.</summary>
    private const string Broken = """
        SELECT count(*) FROM championships.championships c
        WHERE (c.groups_formed_at IS NOT NULL AND c.status <> 'Cancelled' AND NOT EXISTS (SELECT 1 FROM championships.games g WHERE g.championship_id = c.id))
           OR (c.status = 'Finished' AND c.winner_team_id IS NULL)
        """;

    private const string RunningIds =
        "SELECT string_agg(id::text, ' ' ORDER BY id) FROM championships.championships WHERE id::text LIKE '5eed0000-0000-4000-d000-0004%'";

    private NpgsqlDataSource _db = null!;
    private SeedFactory _api = null!;

    public async Task InitializeAsync()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        _db = NpgsqlDataSource.Create(connectionString);

        // A Sunday night half an hour after midnight, on the first day of a month: yesterday is in another month.
        _api = new SeedFactory(connectionString, files.Settings, new FakeTimeProvider(new DateTimeOffset(2032, 1, 31, 20, 30, 0, TimeSpan.Zero)));
    }

    public async Task DisposeAsync()
    {
        await _api.DisposeAsync();
        await _db.DisposeAsync();
        TestPools.Release();
    }

    private DateTimeOffset Now => _api.Clock.GetUtcNow();

    [Fact]
    public async Task One_score_should_be_missing_on_any_day_and_fill_the_bracket_live()
    {
        await SeedAsync();
        var first = (string)(await ScalarAsync(RunningIds))!;
        var waiting = await ShouldBeReadyAsync(first);
        (await ScalarAsync(Broken)).ShouldBe(0L);

        // Again at once: nothing changes.
        var before = await RowsAsync();
        await SeedAsync();
        (await RowsAsync()).ShouldBe(before);

        // The next day, and long after the last day of the championship: the semi-finals move on, the same game still waits.
        foreach (var days in new[] { 1, 15 })
        {
            _api.Clock.Advance(TimeSpan.FromDays(days) + TimeSpan.FromHours(5));
            await SeedAsync();
            (await ScalarAsync(RunningIds)).ShouldBe(first);
            (await ShouldBeReadyAsync(first)).ShouldBe(waiting);
        }

        // Live: the admin enters the score, and the captain of Yasamal FC sees who comes tomorrow.
        var admin = _api.ClientFor(Guid.NewGuid(), Roles.Admin);
        await JsonOf(await admin.PutAsJsonAsync($"{AdminUrl}/{first}/games/{waiting}/result", Score(2, 1)));
        var (view, next) = await NextGameAsync(first);
        new[] { next.GetProperty("teamA").ValueKind, next.GetProperty("teamB").ValueKind }.ShouldAllBe(k => k == JsonValueKind.Object);
        view.GetProperty("games").EnumerateArray().Where(g => TextOf(g, "stage") == "SemiFinal")
            .ShouldAllBe(g => g.GetProperty("teamA").ValueKind == JsonValueKind.Object && g.GetProperty("teamB").ValueKind == JsonValueKind.Object
                && g.GetProperty("slot").ValueKind == JsonValueKind.Object);
        (await ScalarAsync("SELECT string_agg(action || ' ' || details, '|') FROM championships.admin_actions"))
            .ShouldBe($"ResultEntered game {await ScalarAsync($"SELECT number::text FROM championships.games WHERE id = '{waiting}'")}: - → 2:1");

        // The demo again, the same evening and on another day: another championship is ready.
        await SeedAsync();
        var both = ((string)(await ScalarAsync(RunningIds))!).Split(' ');
        both.Length.ShouldBe(2);
        await ShouldBeReadyAsync(both[1]);
        _api.Clock.Advance(TimeSpan.FromDays(1));
        await SeedAsync();
        (await ScalarAsync(RunningIds)).ShouldBe(string.Join(' ', both));
        await ShouldBeReadyAsync(both[1]);
        (await ScalarAsync(Broken)).ShouldBe(0L);
    }

    [Fact]
    public async Task Championships_from_before_there_were_games_should_be_repaired()
    {
        await SeedAsync();

        // Back to stage 12a, with copies that no seed knows: one finished by hand, one running, one that has only its groups.
        await ScalarAsync("""
            DELETE FROM championships.team_times;
            DELETE FROM championships.goals;
            DELETE FROM championships.games;
            DELETE FROM bookings.game_slots;
            DELETE FROM bookings.bookings WHERE kind = 'Championship';
            ALTER TABLE championships.championships DROP CONSTRAINT ck_winner;
            UPDATE championships.championships SET winner_team_id = NULL, second_team_id = NULL, third_team_id = NULL;
            UPDATE championships.championships SET starts_on = starts_on + 4, ends_on = ends_on + 4, registration_until = registration_until + 4
            WHERE id::text LIKE '5eed0000-0000-4000-d000-0004%';
            SELECT 1
            """);
        var (finished, running, closed) = (await CopyAsync(5, "Finished"), await CopyAsync(4, "Running"), await CopyAsync(4, "Closed"));
        await ScalarAsync("""
            ALTER TABLE championships.championships ADD CONSTRAINT ck_winner CHECK (
                CASE WHEN status = 'Finished' THEN num_nulls(winner_team_id, second_team_id, third_team_id) = 0
                     ELSE num_nonnulls(winner_team_id, second_team_id, third_team_id) = 0 END) NOT VALID;
            SELECT 1
            """);
        (await ScalarAsync(Broken)).ShouldBe(5L);

        await SeedAsync();

        (await ScalarAsync(Broken)).ShouldBe(0L);
        await ScalarAsync("ALTER TABLE championships.championships VALIDATE CONSTRAINT ck_winner; SELECT 1");
        var ids = ((string)(await ScalarAsync(RunningIds))!).Split(' ');
        ids.Length.ShouldBe(2);   // the old one cannot give the state of the demo, so there is a new one
        (await StateAsync(ids[0])).ShouldBe("Running 16 games, 12 results");
        await ShouldBeReadyAsync(ids[1]);

        var league = (string)(await ScalarAsync("SELECT id::text FROM championships.championships WHERE id::text LIKE '5eed0000-0000-4000-d000-0005%'"))!;
        (await StateAsync(league)).ShouldBe("Finished 15 games, 15 results");
        (await ScalarAsync($"SELECT count(*) FROM championships.games WHERE championship_id = '{league}' AND result_kind = 'Technical'")).ShouldBe(1L);
        var anybody = _api.ClientFor(Guid.NewGuid(), Roles.Player);
        var table = (await PlayerViewAsync(anybody, Guid.Parse(league))).GetProperty("groups")[0].GetProperty("rows");
        var card = await JsonOf(await anybody.GetAsync($"{Url}/{league}"));
        new[] { "winner", "second", "third" }.Select(p => TextOf(card.GetProperty(p), "id"))
            .ShouldBe(table.EnumerateArray().Take(3).Select(r => TextOf(r.GetProperty("team"), "id")));

        // What an admin made is not played by the seed: the games are there, and the admin can go on.
        (await StateAsync(finished)).ShouldBe("Running 15 games, 0 results");
        (await StateAsync(running)).ShouldBe("Running 16 games, 0 results");
        (await StateAsync(closed)).ShouldBe("Closed 16 games, 0 results");

        var before = await RowsAsync();
        await SeedAsync();
        (await RowsAsync()).ShouldBe(before);
    }

    private Task SeedAsync() => _api.Services.SeedAllAsync(CancellationToken.None);

    /// <summary>What the presentation starts from. Returns the game that waits for its score.</summary>
    private async Task<Guid> ShouldBeReadyAsync(string id)
    {
        var (view, next) = await NextGameAsync(id);
        var mine = TextOf(view.GetProperty("myNextGame"), "teamId");
        TextOf(next, "stage").ShouldBe("SemiFinal");
        new[] { next.GetProperty("teamA"), next.GetProperty("teamB") }
            .Select(t => t.ValueKind == JsonValueKind.Null ? "?" : TextOf(t, "name")).ShouldBe(["Yasamal FC", "?"], ignoreOrder: true);
        BakuTime.DateOf(next.GetProperty("slot").GetProperty("startsAt").GetDateTimeOffset()).ShouldBe(BakuTime.DateOf(Now).AddDays(1));

        var games = view.GetProperty("games").EnumerateArray().ToList();
        var open = games.Where(g => TextOf(g, "stage") == "Group" && g.GetProperty("result").ValueKind == JsonValueKind.Null).ToList();
        var waiting = open.ShouldHaveSingleItem();
        waiting.GetProperty("slot").GetProperty("endsAt").GetDateTimeOffset().ShouldBeLessThanOrEqualTo(Now);
        waiting.GetProperty("isLive").GetBoolean().ShouldBeFalse();
        games.Where(g => TextOf(g, "stage") != "Group").ShouldAllBe(g => g.GetProperty("result").ValueKind == JsonValueKind.Null);

        var group = view.GetProperty("groups").EnumerateArray()
            .Single(g => g.GetProperty("rows").EnumerateArray().Any(r => TextOf(r.GetProperty("team"), "id") == mine));
        TextOf(group, "name").ShouldNotBe(TextOf(waiting, "group"));
        group.GetProperty("rows").EnumerateArray().ShouldAllBe(r => r.GetProperty("played").GetInt32() == 3);
        TextOf(group.GetProperty("rows")[0].GetProperty("team"), "id").ShouldBe(mine);
        view.GetProperty("scorers").GetArrayLength().ShouldBeGreaterThan(5);

        // Every time is a real hour in Bookings: the played ones are over, the others are ahead with a timer.
        (await ScalarAsync($"""
            SELECT count(*) FROM championships.games g
            LEFT JOIN bookings.game_slots s ON s.game_id = g.id AND s.request_no = g.request_no
            LEFT JOIN bookings.bookings b ON b.id = s.booking_id AND b.field_id = g.slot_field_id AND b.kind = 'Championship'
                AND b.period = tstzrange(g.slot_starts_at, g.slot_ends_at) AND b.status = CASE WHEN g.slot_ends_at <= '{Now:O}' THEN 'Completed' ELSE 'Confirmed' END
                AND (b.status = 'Completed' OR EXISTS (
                    SELECT 1 FROM wolverine.wolverine_incoming_envelopes e WHERE position(convert_to(b.id::text, 'UTF8') in e.body) > 0))
            WHERE g.championship_id = '{id}' AND g.slot_field_id IS NOT NULL AND b.id IS NULL
            """)).ShouldBe(0L);
        (await ScalarAsync($"""
            SELECT count(*) FROM championships.games g WHERE g.championship_id = '{id}' AND g.slot_field_id IS NOT NULL
            AND num_nonnulls(g.application_a, g.application_b) <> (SELECT count(*) FROM championships.team_times t
                WHERE t.game_id = g.id AND t.period = tstzrange(g.slot_starts_at, g.slot_ends_at))
            """)).ShouldBe(0L);
        // A semi-final that has moved leaves nothing behind.
        (await ScalarAsync($"""
            SELECT count(*) FROM bookings.bookings b WHERE b.kind = 'Championship' AND b.status = 'Confirmed' AND upper(b.period) > '{Now:O}'
            AND NOT EXISTS (SELECT 1 FROM bookings.game_slots s WHERE s.booking_id = b.id)
            """)).ShouldBe(0L);
        return IdOf(waiting);
    }

    /// <summary>"Növbəti matçınız" of the captain of Yasamal FC.</summary>
    private async Task<(JsonElement View, JsonElement Next)> NextGameAsync(string id)
    {
        var captain = (Guid)(await ScalarAsync("SELECT id FROM identity.users WHERE phone = '+994500000300'"))!;
        var view = await PlayerViewAsync(_api.ClientFor(captain, Roles.Player), Guid.Parse(id));
        var gameId = TextOf(view.GetProperty("myNextGame"), "gameId");
        return (view, view.GetProperty("games").EnumerateArray().Single(g => TextOf(g, "id") == gameId));
    }

    private async Task<string> StateAsync(string id) => (string)(await ScalarAsync($"""
        SELECT c.status || ' ' || (SELECT count(*) || ' games, ' || count(result_kind) || ' results' FROM championships.games WHERE championship_id = c.id)
        FROM championships.championships c WHERE c.id = '{id}'
        """))!;

    /// <summary>Everything of the championships and their hours, to see that nothing has changed.</summary>
    private async Task<string> RowsAsync() => (string)(await ScalarAsync("""
        SELECT concat_ws(' ',
            (SELECT md5(string_agg(c::text, '' ORDER BY id)) FROM championships.championships c),
            (SELECT md5(string_agg(g::text, '' ORDER BY id)) FROM championships.games g),
            (SELECT md5(string_agg(t::text, '' ORDER BY t::text)) FROM championships.team_times t),
            (SELECT md5(string_agg(s::text, '' ORDER BY game_id)) FROM bookings.game_slots s),
            (SELECT md5(string_agg(b::text, '' ORDER BY id)) FROM bookings.bookings b WHERE kind = 'Championship'),
            (SELECT count(*) FROM championships.goals), (SELECT count(*) FROM championships.admin_actions))
        """))!;

    /// <summary>The first seeded championship of this kind with other ids.</summary>
    private async Task<string> CopyAsync(int kind, string status)
    {
        var id = Guid.NewGuid();
        await ScalarAsync($"""
            CREATE TEMP TABLE c AS SELECT * FROM championships.championships WHERE id = '5eed0000-0000-4000-d000-{kind:D4}00000001';
            UPDATE c SET id = '{id}', status = '{status}';
            CREATE TEMP TABLE a AS SELECT *, gen_random_uuid() AS new_id FROM championships.applications WHERE championship_id = '5eed0000-0000-4000-d000-{kind:D4}00000001';
            CREATE TEMP TABLE s AS SELECT p.*, a.new_id FROM championships.squad_players p JOIN a ON a.id = p.application_id;
            UPDATE a SET id = new_id, championship_id = '{id}';
            UPDATE s SET application_id = new_id, championship_id = '{id}';
            ALTER TABLE a DROP COLUMN new_id;
            ALTER TABLE s DROP COLUMN new_id;
            INSERT INTO championships.championships SELECT * FROM c;
            INSERT INTO championships.applications SELECT * FROM a;
            INSERT INTO championships.squad_players SELECT * FROM s;
            DROP TABLE c, a, s;
            SELECT 1
            """);
        return id.ToString();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var command = _db.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }
}

/// <summary>The real Api in Development, as the seed step needs it, on its own database and day; only the sign-in is replaced.</summary>
internal sealed class SeedFactory(string connectionString, Dictionary<string, string?> settings, FakeTimeProvider clock) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Clock => clock;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        foreach (var (key, value) in TestSecrets.Settings.Concat(settings))
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            });
        });
    }

    public HttpClient ClientFor(Guid userId, string role)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, role);
        return client;
    }
}
