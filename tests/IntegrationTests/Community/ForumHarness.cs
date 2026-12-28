using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Bookings;
using IntegrationTests.Matches;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Community;

/// <summary>The calls of docs/api/community.yaml.</summary>
internal static class ForumCalls
{
    public const string Forum = "/api/v1/forum";
    public const string Admin = "/api/v1/admin/forum";

    public static Task<HttpResponseMessage> PostTopicAsync(
        this HttpClient http, string title = "Test mövzusu", string text = "Mətn", string section = "Tactics", Guid? complexId = null,
        Guid? requestId = null) =>
        http.PostAsJsonAsync($"{Forum}/topics", new { requestId = requestId ?? Guid.NewGuid(), section, complexId, title, text });

    public static async Task<Guid> TopicAsync(
        this HttpClient http, string title = "Test mövzusu", string text = "Mətn", string section = "Tactics") =>
        (await JsonOf(await http.PostTopicAsync(title, text, section))).GetProperty("id").GetGuid();

    public static Task<HttpResponseMessage> PostReplyAsync(
        this HttpClient http, Guid topicId, string text = "Cavab", Guid? quotedId = null, Guid? requestId = null) =>
        http.PostAsJsonAsync($"{Forum}/topics/{topicId}/replies", new { requestId = requestId ?? Guid.NewGuid(), text, quotedId });

    public static async Task<Guid> ReplyAsync(this HttpClient http, Guid topicId, string text = "Cavab", Guid? quotedId = null) =>
        (await JsonOf(await http.PostReplyAsync(topicId, text, quotedId))).GetProperty("id").GetGuid();

    public static Task<HttpResponseMessage> LikeAsync(this HttpClient http, Guid messageId) =>
        http.PutAsync($"{Forum}/messages/{messageId}/like", null);

    public static Task<HttpResponseMessage> UnlikeAsync(this HttpClient http, Guid messageId) =>
        http.DeleteAsync($"{Forum}/messages/{messageId}/like");

    public static Task<HttpResponseMessage> ComplainAsync(
        this HttpClient http, Guid messageId, string reason = "Insult", string? comment = null) =>
        http.PostAsJsonAsync($"{Forum}/messages/{messageId}/complaints", new { reason, comment });

    public static async Task<JsonElement> StartAsync(this HttpClient http) => await JsonOf(await http.GetAsync(Forum));

    public static async Task<JsonElement> ReadAsync(this HttpClient http, Guid topicId, string query = "") =>
        await JsonOf(await http.GetAsync($"{Forum}/topics/{topicId}{query}"));

    public static async Task<JsonElement> ListAsync(
        this HttpClient http, string section = "Tactics", string sort = "New", string? cursor = null, int pageSize = 20) =>
        await JsonOf(await http.GetAsync($"{Forum}/topics?section={section}&sort={sort}&pageSize={pageSize}"
            + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}")));

    // ---- admins ----

    public static Task<HttpResponseMessage> DecideAsync(this HttpClient admin, Guid messageId, string decision = "Hide") =>
        admin.PostAsJsonAsync($"{Admin}/messages/{messageId}/decide", new { decision });

    public static Task<HttpResponseMessage> ShowAsync(this HttpClient admin, Guid messageId, string reason = "Səhvən gizlədilib") =>
        admin.PostAsJsonAsync($"{Admin}/messages/{messageId}/show", new { reason });

    public static Task<HttpResponseMessage> LiftBanAsync(this HttpClient admin, Guid playerId, string reason = "Üzr istədi") =>
        admin.PostAsJsonAsync($"{Admin}/players/{playerId}/lift-writing-ban", new { reason });

    public static Task<HttpResponseMessage> PinAsync(this HttpClient admin, Guid topicId) =>
        admin.PutAsync($"{Admin}/topics/{topicId}/pin", null);

    public static Task<HttpResponseMessage> UnpinAsync(this HttpClient admin, Guid topicId) =>
        admin.DeleteAsync($"{Admin}/topics/{topicId}/pin");

    public static async Task<JsonElement> ComplaintsAsync(this HttpClient admin, string query = "") =>
        await JsonOf(await admin.GetAsync($"{Admin}/complaints{query}"));

    public static async Task<JsonElement> MessageAsync(this HttpClient admin, Guid messageId) =>
        await JsonOf(await admin.GetAsync($"{Admin}/messages/{messageId}"));

    // ---- reading ----

    public static Guid[] Ids(this JsonElement list, string property = "items", string id = "id") =>
        [.. list.GetProperty(property).EnumerateArray().Select(i => i.GetProperty(id).GetGuid())];

    public static async Task ShouldBeAsync(this Task<HttpResponseMessage> call, string codeOrStatus) =>
        (await CodeOf(await call)).ShouldBe(codeOrStatus);
}

/// <summary>The real Api with an empty forum on a fake clock. Only Fields is a stand-in.</summary>
internal sealed class ForumHarness : IAsyncDisposable
{
    private readonly PostgresFixture _postgres;

    private ForumHarness(PostgresFixture postgres, Dictionary<string, string?> settings)
    {
        _postgres = postgres;
        Api = new ApiFactory(postgres, settings, clock: Clock);
        Admin = Api.ClientFor(AdminId, Roles.Admin);
    }

    /// <param name="limitPerMinute">Null for the real limit.</param>
    public static async Task<ForumHarness> StartAsync(PostgresFixture postgres, int? limitPerMinute = 100_000)
    {
        await ClearAsync(postgres);
        return new ForumHarness(
            postgres, limitPerMinute is null ? [] : new() { ["RateLimiting:ForumPostsPerMinute"] = limitPerMinute.ToString() });
    }

    /// <summary>The lists and counts are about the whole forum, and tests of the collection run one at a time.</summary>
    public static async Task ClearAsync(PostgresFixture postgres)
    {
        await using var command = postgres.DataSource.CreateCommand("""
            ALTER TABLE community.admin_actions DISABLE TRIGGER tr_admin_actions_append_only;
            TRUNCATE community.admin_actions, community.complaints, community.likes, community.messages, community.topics, community.writing_bans, community.requests;
            ALTER TABLE community.admin_actions ENABLE TRIGGER tr_admin_actions_append_only;
            """);
        await command.ExecuteNonQueryAsync();
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2039, 3, 1, 8, 0, 0, TimeSpan.Zero));

    public DateTimeOffset Now => Clock.GetUtcNow();

    public ApiFactory Api { get; }

    public Guid AdminId { get; } = Guid.NewGuid();

    public HttpClient Admin { get; }

    public HttpClient AnotherAdmin() => Api.ClientFor(Guid.NewGuid(), Roles.Admin);

    public async ValueTask DisposeAsync()
    {
        var errors = Api.Errors.ToArray();
        await Api.DisposeAsync();
        errors.ShouldBeEmpty("unexpected exceptions behind a 500");
    }

    /// <param name="rating">Null is a new player.</param>
    public async Task<TestPlayer> PlayerAsync(string? name = null, int? rating = 1500)
    {
        var id = Guid.NewGuid();
        name ??= $"P{id:N}"[..12];
        await ExecuteAsync($"""
            INSERT INTO players.players (id, name, name_search, position, district, experience, rating, rated_matches, selfie_status, created_at)
            VALUES ('{id}', '{name}', '{name.ToLowerInvariant()}', 'Forward', 'Yasamal', 'Regular', {rating ?? 1234}, {(rating is null ? 9 : 10)}, 'None', now())
            """);
        return new TestPlayer(id, name, Api.ClientFor(id, Roles.Player));
    }

    public async Task<List<TestPlayer>> PlayersAsync(int count)
    {
        var players = new List<TestPlayer>();
        for (var i = 0; i < count; i++)
        {
            players.Add(await PlayerAsync());
        }

        return players;
    }

    /// <summary>Hides a message as on A-14: a new player complains, the admin decides.</summary>
    public async Task HideAsync(Guid messageId, string decision = "Hide")
    {
        await (await PlayerAsync()).Http.ComplainAsync(messageId).ShouldBeAsync("NoContent");
        await Admin.DecideAsync(messageId, decision).ShouldBeAsync("NoContent");
    }

    /// <summary>The log in the order of writing: "MessageHidden: Insult 1". A reason comes before the details.</summary>
    public Task<string> LogAsync() => ScalarAsync<string>("""
        SELECT coalesce(string_agg(action || ': ' || concat_ws('; ', reason, details), ' | ' ORDER BY xmin::text::bigint, action), '')
        FROM community.admin_actions
        """);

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

    /// <summary>All at once. The codes or statuses, sorted.</summary>
    public static async Task<List<string>> TogetherAsync(IEnumerable<Func<Task<HttpResponseMessage>>> calls)
    {
        var answers = await Task.WhenAll(calls.Select(c => Task.Run(c)));
        var codes = new List<string>();
        foreach (var answer in answers)
        {
            codes.Add(await CodeOf(answer));
        }

        return [.. codes.Order(StringComparer.Ordinal)];
    }
}
