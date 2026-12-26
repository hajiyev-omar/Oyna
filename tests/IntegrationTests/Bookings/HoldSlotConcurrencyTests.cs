using Common.Identity;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Bookings;

/// <summary>
/// Real races over HTTP against real PostgreSQL. Every request waits inside the handler until all of them have
/// arrived (<see cref="FakeFieldsQueries.RequireConcurrency"/>), so they hit the database at the same moment.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class HoldSlotConcurrencyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Url = "/api/v1/bookings/holds";
    private const int Racers = 20;
    private const int PoolSize = 50;

    private ApiFactory _factory = null!;

    private NpgsqlDataSource Db => postgres.DataSource;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres, new()
        {
            // The pool must serve 20 parallel requests (each takes one connection), so it is set explicitly, not left to a default.
            ["ConnectionStrings:Database"] = $"{postgres.ConnectionString};Maximum Pool Size={PoolSize}",
            // The per-user limit (5 a minute) would turn the one-player race into 429s; it is tested in HoldSlotApiTests.
            ["RateLimiting:SlotHoldsPerMinute"] = "1000",
        });

        // The factory starts its host on first use and is not thread-safe: twenty racers that create their clients
        // together would start twenty hosts.
        _ = _factory.Server;
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private sealed record Outcome(HttpStatusCode Status, string? Code);

    private static DateTimeOffset Start => DateTimeOffset.UtcNow.AddDays(2);

    private async Task<Outcome[]> RaceAsync(IReadOnlyList<(Guid User, object Body)> calls)
    {
        _factory.Fields.RequireConcurrency(calls.Count);

        var tasks = calls.Select(call => Task.Run(async () =>
        {
            var response = await _factory.ClientFor(call.User, Roles.Player).PostAsJsonAsync(Url, call.Body);
            string? code = null;
            if (!response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadFromJsonAsync<JsonElement>();
                code = json.TryGetProperty("code", out var c) ? c.GetString() : null;
            }

            return new Outcome(response.StatusCode, code);
        }));

        return await Task.WhenAll(tasks);
    }

    private static object Body(Guid fieldId, DateTimeOffset start) =>
        new { requestId = Guid.NewGuid(), fieldId, startsAt = start, endsAt = start.AddHours(1) };

    private async Task<long> CountAsync(string sql, Guid id)
    {
        await using var command = Db.CreateCommand(sql);
        command.Parameters.AddWithValue("a", id);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private string HostErrors() =>
        _factory.Errors.IsEmpty
            ? string.Empty
            : " | unexpected exceptions: " + string.Join(" || ", _factory.Errors.GroupBy(e => e).Select(g => $"{g.Count()}x {g.Key}"));

    private static string Describe(IEnumerable<Outcome> outcomes) =>
        string.Join(", ", outcomes.GroupBy(o => $"{(int)o.Status} {o.Code}").OrderBy(g => g.Key).Select(g => $"{g.Count()}x {g.Key}"));

    // ---- 1. twenty different players, one slot ----

    [Fact]
    public async Task The_pool_is_large_enough_for_the_race()
    {
        new NpgsqlConnectionStringBuilder($"{postgres.ConnectionString};Maximum Pool Size={PoolSize}").MaxPoolSize
            .ShouldBeGreaterThanOrEqualTo(Racers);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Twenty_players_for_one_slot_should_give_exactly_one_hold_and_nineteen_slot_taken()
    {
        var field = Guid.NewGuid();
        var start = Start;

        var outcomes = await RaceAsync(Enumerable.Range(0, Racers).Select(_ => (Guid.NewGuid(), Body(field, start))).ToList());

        await AssertOneWinnerAsync(outcomes, "Bookings.SlotTaken", field);
    }

    private async Task AssertOneWinnerAsync(Outcome[] outcomes, string loserCode, Guid field)
    {
        var summary = Describe(outcomes) + HostErrors();
        outcomes.Count(o => (int)o.Status >= 500).ShouldBe(0, $"no 500 is acceptable: {summary}");
        outcomes.Count(o => o.Status == HttpStatusCode.Created).ShouldBe(1, summary);
        outcomes.Count(o => o.Status == HttpStatusCode.Conflict && o.Code == loserCode).ShouldBe(Racers - 1, summary);
        (await CountAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a AND status = 'Held'", field)).ShouldBe(1);
    }

    // ---- 2. one player, twenty requests, twenty different slots ----

    [Fact]
    public async Task One_player_with_twenty_parallel_requests_for_different_slots_should_hold_exactly_one()
    {
        var user = Guid.NewGuid();
        var start = Start;
        // Different fields: only the player's own limit can stop them, not the slot constraint.
        var fields = Enumerable.Range(0, Racers).Select(_ => Guid.NewGuid()).ToList();

        var outcomes = await RaceAsync(fields.Select(f => (user, Body(f, start))).ToList());

        var summary = Describe(outcomes) + HostErrors();
        outcomes.Count(o => (int)o.Status >= 500).ShouldBe(0, $"no 500 is acceptable: {summary}");
        outcomes.Count(o => o.Status == HttpStatusCode.Created).ShouldBe(1, summary);
        outcomes.Count(o => o.Status == HttpStatusCode.Conflict && o.Code == "Bookings.HoldAlreadyActive").ShouldBe(Racers - 1, summary);
        (await CountAsync("SELECT count(*) FROM bookings.bookings WHERE held_by = @a AND status = 'Held'", user)).ShouldBe(1);
    }

    // ---- 3. twenty players, twenty different slots ----

    [Fact]
    public async Task Twenty_players_for_twenty_different_slots_should_all_succeed()
    {
        var field = Guid.NewGuid();   // one field, back-to-back hours: the constraint must not over-block neighbours
        var start = Start;

        var outcomes = await RaceAsync(Enumerable.Range(0, Racers)
            .Select(i => (Guid.NewGuid(), Body(field, start.AddHours(i)))).ToList());

        var summary = Describe(outcomes);
        outcomes.Count(o => o.Status == HttpStatusCode.Created).ShouldBe(Racers, summary);
        (await CountAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a AND status = 'Held'", field)).ShouldBe(Racers);
    }

    // ---- 4. test 1 thirty times ----

    [Fact]
    public async Task Twenty_players_for_one_slot_should_stay_stable_over_thirty_rounds()
    {
        var failures = new List<string>();

        for (var round = 1; round <= 30; round++)
        {
            var field = Guid.NewGuid();
            var start = Start;

            var outcomes = await RaceAsync(Enumerable.Range(0, Racers).Select(_ => (Guid.NewGuid(), Body(field, start))).ToList());

            var held = await CountAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a AND status = 'Held'", field);
            var ok = outcomes.Count(o => (int)o.Status >= 500) == 0
                     && outcomes.Count(o => o.Status == HttpStatusCode.Created) == 1
                     && outcomes.Count(o => o.Status == HttpStatusCode.Conflict && o.Code == "Bookings.SlotTaken") == Racers - 1
                     && held == 1;
            if (!ok)
            {
                failures.Add($"round {round}: {Describe(outcomes)}; held rows = {held}{HostErrors()}");
                _factory.Errors.Clear();
            }
        }

        failures.ShouldBeEmpty(string.Join(Environment.NewLine, failures));
    }
}
