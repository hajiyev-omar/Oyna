using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Bookings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Settings.Data;
using Shouldly;

namespace IntegrationTests.Settings;

/// <summary>
/// HTTP contract of docs/api/settings.yaml. The table is append-only and shared by the collection, so every test
/// starts from the version it finds and the defaults are saved again at the end.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SettingsApiTests : IAsyncLifetime
{
    private const string Url = "/api/v1/admin/settings";

    private static readonly Dictionary<string, int> Defaults = new()
    {
        ["freeCancellationHours"] = 24,
        ["activeMatchLimit"] = 2,
        ["holdMinutes"] = 10,
        ["minLeadMinutes"] = 60,
        ["entryOpensMinutes"] = 30,
        ["secondCaptainHours"] = 24,
        ["noResultHours"] = 72,
        ["autoBlockNoShows"] = 3,
    };

    private readonly PostgresFixture _postgres;
    private readonly ApiFactory _factory;
    private readonly Guid _adminId = Guid.NewGuid();
    private readonly HttpClient _admin;

    public SettingsApiTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _factory = new ApiFactory(postgres);
        _admin = _factory.ClientFor(_adminId, Roles.Admin);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        (await SaveAsync(await VersionAsync())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task The_migration_should_add_version_1_with_the_defaults()
    {
        await using var command = _postgres.DataSource.CreateCommand("""
            SELECT concat_ws(',', free_cancellation_hours, active_match_limit, hold_minutes, min_lead_minutes,
                             entry_opens_minutes, second_captain_hours, no_result_hours, auto_block_no_shows)
            FROM settings.versions WHERE version = 1 AND changed_by IS NULL
            """);

        (await command.ExecuteScalarAsync()).ShouldBe("24,2,10,60,30,24,72,3");
    }

    [Fact]
    public async Task Only_an_admin_should_get_in()
    {
        foreach (var (client, expected) in new[]
                 {
                     (_factory.CreateClient(), HttpStatusCode.Unauthorized),
                     (_factory.ClientFor(Guid.NewGuid(), Roles.Player, Roles.Owner), HttpStatusCode.Forbidden),
                 })
        {
            (await client.GetAsync(Url)).StatusCode.ShouldBe(expected);
            (await client.GetAsync($"{Url}/history")).StatusCode.ShouldBe(expected);
            (await client.PutAsJsonAsync(Url, Body(1))).StatusCode.ShouldBe(expected);
        }
    }

    [Fact]
    public async Task A_save_should_make_a_new_version_and_a_history_item()
    {
        var version = await VersionAsync();

        var response = await SaveAsync(version, ("autoBlockNoShows", 4), ("holdMinutes", 15));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await JsonOf(response);
        saved.GetProperty("version").GetInt32().ShouldBe(version + 1);
        saved.GetProperty("changedBy").GetGuid().ShouldBe(_adminId);
        var current = await JsonOf(await _admin.GetAsync(Url));
        current.GetProperty("autoBlockNoShows").GetInt32().ShouldBe(4);
        current.GetProperty("holdMinutes").GetInt32().ShouldBe(15);
        current.GetProperty("noResultHours").GetInt32().ShouldBe(72);

        var item = (await HistoryAsync(1, 1)).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("version").GetInt32().ShouldBe(version + 1);
        item.GetProperty("changedBy").GetGuid().ShouldBe(_adminId);
        item.GetProperty("changedAt").GetDateTimeOffset()
            .ShouldBeInRange(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        item.GetProperty("changes").EnumerateArray()
            .Select(c => $"{c.GetProperty("setting")} {c.GetProperty("oldValue")} {c.GetProperty("newValue")}")
            .ShouldBe(["holdMinutes 10 15", "autoBlockNoShows 3 4"]);
    }

    [Fact]
    public async Task History_pages_should_be_newest_first_and_leave_out_the_defaults()
    {
        var version = await VersionAsync();
        await SaveAsync(version, ("holdMinutes", 11));
        await SaveAsync(version + 1, ("holdMinutes", 12));

        var first = await HistoryAsync(1, 1);
        var second = await HistoryAsync(2, 1);
        var last = await HistoryAsync(version + 1, 1);
        var beyond = await HistoryAsync(version + 2, 1);

        VersionsOf(first).ShouldBe([version + 2]);
        VersionsOf(second).ShouldBe([version + 1]);
        VersionsOf(last).ShouldBe([2]);
        VersionsOf(beyond).ShouldBeEmpty();
        first.GetProperty("total").GetInt32().ShouldBe(version + 1);
        (await CodeOf(await _admin.GetAsync($"{Url}/history?page=0"))).ShouldBe("Validation.Page");
    }

    [Fact]
    public async Task Saving_the_same_values_should_not_make_a_version()
    {
        var version = await VersionAsync();
        await SaveAsync(version, ("holdMinutes", 14));

        var again = await SaveAsync(version + 1, ("holdMinutes", 14));

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await VersionAsync()).ShouldBe(version + 1);
    }

    [Fact]
    public async Task A_stale_version_should_conflict_and_change_nothing()
    {
        var version = await VersionAsync();
        await SaveAsync(version, ("holdMinutes", 14));

        var stale = await SaveAsync(version, ("holdMinutes", 15));

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(stale)).ShouldBe("Settings.VersionConflict");
        (await JsonOf(await _admin.GetAsync(Url))).GetProperty("holdMinutes").GetInt32().ShouldBe(14);
    }

    [Fact]
    public async Task Of_parallel_saves_on_one_version_exactly_one_should_succeed()
    {
        const int admins = 8;
        for (var round = 0; round < 5; round++)
        {
            var version = await VersionAsync();

            var responses = await Task.WhenAll(Enumerable.Range(0, admins)
                .Select(i => SaveAsync(version, ("noResultHours", 100 + (round * admins) + i))));

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(admins - 1);
            (await VersionAsync()).ShouldBe(version + 1);
        }
    }

    [Fact]
    public async Task The_database_should_let_only_one_of_two_writers_have_the_next_version()
    {
        // Both rows are based on the same version, so the read in the handler cannot help: only the key decides.
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SettingsDbContext>();
        var current = await db.CurrentAsync(CancellationToken.None);
        await SaveAsync(current.Version, ("holdMinutes", 14));

        db.Versions.Add(current.Next(current.ToValues() with { HoldMinutes = 25 }, _adminId, DateTimeOffset.UtcNow));

        var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
        failure.InnerException.ShouldBeOfType<PostgresException>().ConstraintName.ShouldBe("pk_versions");
    }

    [Theory]
    [InlineData("holdMinutes", 31, "Validation.HoldMinutes")]
    [InlineData("minLeadMinutes", 44, "Validation.MinLeadMinutes")]
    [InlineData("minLeadMinutes", 54, "Validation.MinLeadMinutes")]
    [InlineData("activeMatchLimit", null, "Validation.ActiveMatchLimit")]
    public async Task A_bad_or_missing_value_should_be_refused(string name, int? value, string code)
    {
        var version = await VersionAsync();
        var body = Body(version);
        body.Remove(name);
        if (value is { } v)
        {
            body[name] = v;
        }

        var response = await _admin.PutAsJsonAsync(Url, body);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe(code);
        (await VersionAsync()).ShouldBe(version);
    }

    [Theory]
    [InlineData("UPDATE settings.versions SET hold_minutes = 20")]
    [InlineData("DELETE FROM settings.versions")]
    [InlineData("TRUNCATE settings.versions")]
    public async Task Saved_versions_should_be_append_only(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);

        var failure = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        failure.MessageText.ShouldContain("append-only");
    }

    [Fact]
    public async Task Migrations_should_match_the_model()
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<SettingsDbContext>().Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task A_saved_hold_time_should_apply_to_the_next_booking_only()
    {
        var player = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var other = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var body = new { requestId = Guid.NewGuid(), fieldId = Guid.NewGuid(), startsAt = start, endsAt = start.AddHours(1) };
        var before = await HoldAsync(player, body);

        (await SaveAsync(await VersionAsync(), ("holdMinutes", 15))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var replay = await HoldAsync(player, body);
        var after = await HoldAsync(other, body with { requestId = Guid.NewGuid(), fieldId = Guid.NewGuid() });

        HeldFor(before).ShouldBe(TimeSpan.FromMinutes(10));
        replay.GetProperty("holdExpiresAt").GetDateTimeOffset().ShouldBe(before.GetProperty("holdExpiresAt").GetDateTimeOffset());
        HeldFor(after).ShouldBe(TimeSpan.FromMinutes(15));
    }

    private static TimeSpan HeldFor(JsonElement hold) =>
        hold.GetProperty("holdExpiresAt").GetDateTimeOffset() - hold.GetProperty("serverTime").GetDateTimeOffset();

    private static async Task<JsonElement> HoldAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/v1/bookings/holds", body);
        response.IsSuccessStatusCode.ShouldBeTrue();
        return await JsonOf(response);
    }

    private static Dictionary<string, int> Body(int version, params (string Name, int Value)[] changes)
    {
        var body = new Dictionary<string, int>(Defaults) { ["version"] = version };
        foreach (var (name, value) in changes)
        {
            body[name] = value;
        }

        return body;
    }

    private Task<HttpResponseMessage> SaveAsync(int version, params (string Name, int Value)[] changes) =>
        _admin.PutAsJsonAsync(Url, Body(version, changes));

    private async Task<int> VersionAsync() => (await JsonOf(await _admin.GetAsync(Url))).GetProperty("version").GetInt32();

    private async Task<JsonElement> HistoryAsync(int page, int pageSize) =>
        await JsonOf(await _admin.GetAsync($"{Url}/history?page={page}&pageSize={pageSize}"));

    private static int[] VersionsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("version").GetInt32())];

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        (await JsonOf(response)).GetProperty("code").GetString();
}
