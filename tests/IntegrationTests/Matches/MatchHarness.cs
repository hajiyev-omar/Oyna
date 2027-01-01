using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookings;
using Common.Identity;
using IntegrationTests.Bookings;
using Matches;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;
using Wolverine;

namespace IntegrationTests.Matches;

internal sealed record TestPlayer(Guid Id, string Name, HttpClient Http);

/// <param name="Start">Start of the slot, one hour long.</param>
internal sealed record TestMatch(Guid Id, Guid BookingId, Guid FieldId, TestPlayer Captain, DateTimeOffset Start);

/// <summary>
/// The real Api with all modules on a fake clock; only Fields is a stand-in, so every slot is open. Timers never fire by
/// themselves: Wolverine waits for the real clock, and tests send the messages.
/// </summary>
/// <param name="realFields">For complexes with hours and prices in the database.</param>
internal sealed class MatchHarness(
    PostgresFixture postgres, Dictionary<string, string?>? moreSettings = null, bool realFields = false) : IAsyncDisposable
{
    public const string MatchesUrl = "/api/v1/matches";
    public const string Holds = "/api/v1/bookings/holds";

    /// <summary>A moment of its own for every test: the list of open matches is shared.</summary>
    private static int _days;

    public FakeTimeProvider Clock { get; } =
        new(new DateTimeOffset(2031, 1, 1, 8, 0, 0, TimeSpan.Zero).AddDays(20 * Interlocked.Increment(ref _days)));

    public ApiFactory Api => field ??= new ApiFactory(
        postgres,
        new(moreSettings ?? [])
        {
            ["RateLimiting:MatchRequestsPerMinute"] = "100000",
            ["RateLimiting:SlotHoldsPerMinute"] = "100000",
            ["RateLimiting:ScansPerMinute"] = "100000",
        },
        clock: Clock,
        realFields: realFields);

    public DateTimeOffset Now => Clock.GetUtcNow();

    public NpgsqlDataSource Db => postgres.DataSource;

    public async ValueTask DisposeAsync() => await Api.DisposeAsync();

    // ---- players ----

    /// <param name="rating">Null is a new player, with a hidden rating of 1234.</param>
    public async Task<TestPlayer> PlayerAsync(int? rating = 1500, string position = "Forward", string? name = null)
    {
        var id = Guid.NewGuid();
        name ??= $"P{id:N}"[..12];
        await ExecuteAsync($"""
            INSERT INTO players.players (id, name, name_search, position, district, experience, rating, rated_matches, selfie_status, created_at)
            VALUES ('{id}', '{name}', '{name.ToLowerInvariant()}', '{position}', 'Yasamal', 'Regular', {rating ?? 1234}, {(rating is null ? 9 : 10)}, 'None', now())
            """);
        return new TestPlayer(id, name, Api.ClientFor(id, Roles.Player));
    }

    public TestPlayer WithoutProfile()
    {
        var id = Guid.NewGuid();
        return new TestPlayer(id, string.Empty, Api.ClientFor(id, Roles.Player));
    }

    public Task MakeFriendsAsync(TestPlayer a, TestPlayer b)
    {
        var (low, high) = a.Id.CompareTo(b.Id) < 0 ? (a.Id, b.Id) : (b.Id, a.Id);
        return ExecuteAsync($"""
            INSERT INTO players.friendships (low_id, high_id, requested_by, status, requested_at, accepted_at)
            VALUES ('{low}', '{high}', '{a.Id}', 'Friends', now(), now())
            """);
    }

    // ---- holds and matches ----

    public Task<HttpResponseMessage> PostHoldAsync(TestPlayer player, Guid fieldId, DateTimeOffset start, Guid? requestId = null) =>
        player.Http.PostAsJsonAsync(
            Holds, new { requestId = requestId ?? Guid.NewGuid(), fieldId, startsAt = start, endsAt = start.AddHours(1) });

    public async Task<Guid> HoldAsync(TestPlayer player, DateTimeOffset start, Guid? fieldId = null) =>
        (await JsonOf(await PostHoldAsync(player, fieldId ?? Guid.NewGuid(), start))).GetProperty("bookingId").GetGuid();

    public static Task<HttpResponseMessage> PostMatchAsync(
        TestPlayer captain,
        Guid bookingId,
        string access = "Open",
        int? min = null,
        int? max = null,
        string? position = null,
        Guid? requestId = null) =>
        captain.Http.PostAsJsonAsync(MatchesUrl, new
        {
            requestId = requestId ?? Guid.NewGuid(), bookingId, access, ratingMin = min, ratingMax = max, neededPosition = position,
        });

    /// <summary>A match with a confirmed booking, by default in 5 days: leaving is still free.</summary>
    public async Task<TestMatch> MatchAsync(
        TestPlayer? captain = null,
        DateTimeOffset? start = null,
        string access = "Open",
        int? min = null,
        int? max = null,
        string? position = null,
        Guid? field = null)
    {
        captain ??= await PlayerAsync();
        var startsAt = start ?? Now.AddDays(5);
        var fieldId = field ?? Guid.NewGuid();
        var booking = await HoldAsync(captain, startsAt, fieldId);
        var match = await JsonOf(await PostMatchAsync(captain, booking, access, min, max, position));
        await WaitForBookingAsync(booking, "Confirmed");
        return new TestMatch(match.GetProperty("id").GetGuid(), booking, fieldId, captain, startsAt);
    }

    public static Task<HttpResponseMessage> JoinAsync(TestPlayer player, TestMatch match, Guid? requestId = null) =>
        player.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/join", new { requestId = requestId ?? Guid.NewGuid() });

    public static Task<HttpResponseMessage> JoinByCodeAsync(TestPlayer player, string code, Guid? requestId = null) =>
        player.Http.PostAsJsonAsync($"/api/v1/match-invites/{code}/join", new { requestId = requestId ?? Guid.NewGuid() });

    public static Task<HttpResponseMessage> InviteAsync(TestMatch match, params TestPlayer[] friends) =>
        match.Captain.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/invitations", new { playerIds = friends.Select(p => p.Id) });

    public static Task<HttpResponseMessage> LeaveAsync(TestPlayer player, TestMatch match) =>
        player.Http.PostAsync($"{MatchesUrl}/{match.Id}/leave", null);

    public static Task<HttpResponseMessage> CancelAsync(TestPlayer player, TestMatch match) =>
        player.Http.PostAsync($"{MatchesUrl}/{match.Id}/cancel", null);

    public static Task<HttpResponseMessage> RemoveAsync(TestPlayer captain, TestMatch match, TestPlayer player) =>
        captain.Http.DeleteAsync($"{MatchesUrl}/{match.Id}/seats/{player.Id}");

    public static Task<HttpResponseMessage> HandOverAsync(TestPlayer captain, TestMatch match, TestPlayer player, bool leave = false) =>
        captain.Http.PutAsJsonAsync($"{MatchesUrl}/{match.Id}/captain", new { playerId = player.Id, leave });

    public static Task<HttpResponseMessage> WriteInAsync(TestMatch match, TestPlayer friend, Guid? requestId = null) =>
        match.Captain.Http.PostAsJsonAsync(
            $"{MatchesUrl}/{match.Id}/seats", new { requestId = requestId ?? Guid.NewGuid(), playerId = friend.Id });

    /// <summary>Rated players take places by the link until <paramref name="upTo"/> are taken.</summary>
    public async Task<List<TestPlayer>> FillAsync(TestMatch match, int upTo = 10)
    {
        var code = TextOf(await JsonOf(await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link")), "code");
        var players = new List<TestPlayer>();
        for (var taken = await TakenAsync(match); taken < upTo; taken++)
        {
            players.Add(await PlayerAsync());
            await JsonOf(await JoinByCodeAsync(players[^1], code));
        }

        return players;
    }

    public static async Task<JsonElement> ViewAsync(TestPlayer player, TestMatch match) =>
        await JsonOf(await player.Http.GetAsync($"{MatchesUrl}/{match.Id}"));

    public static string TextOf(JsonElement json, string property) => json.GetProperty(property).ToString();

    // ---- time ----

    public Task GatheringEndedAsync(TestMatch match) => SendAsync(new MatchesModule.GatheringEnded(match.Id));

    public Task HoldExpiredAsync(Guid bookingId) => SendAsync(new BookingsModule.HoldExpired(bookingId));

    public Task BookingEndedAsync(TestMatch match) => SendAsync(new BookingsModule.BookingEnded(match.BookingId));

    /// <summary>Handles a message now, through Wolverine and Api's handler.</summary>
    public Task SendAsync(object message) => Api.Services.GetRequiredService<IMessageBus>().InvokeAsync(message);

    /// <summary>The events travel after the commit: wait for their result.</summary>
    public async Task WaitForBookingAsync(Guid bookingId, string status)
    {
        var last = string.Empty;
        for (var i = 0; i < 400; i++)
        {
            last = await ScalarAsync<string>($"SELECT status FROM bookings.bookings WHERE id = '{bookingId}'");
            if (last == status)
            {
                return;
            }

            await Task.Delay(25);
        }

        last.ShouldBe(status, $"booking {bookingId}");
    }

    // ---- database ----

    public async Task ExecuteAsync(string sql)
    {
        await using var command = Db.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var command = Db.CreateCommand(sql);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public Task<long> TakenAsync(TestMatch match) =>
        ScalarAsync<long>($"SELECT count(*) FROM matches.seats WHERE match_id = '{match.Id}' AND status = 'Taken'");

    // ---- answers ----

    public static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>The stable code of an error, or the status of a success: one word to compare.</summary>
    public static async Task<string> CodeOf(HttpResponseMessage response) =>
        response.IsSuccessStatusCode
            ? response.StatusCode.ToString()
            : (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    public static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code) =>
        (response.StatusCode, await CodeOf(response)).ShouldBe((status, code));
}
