using System.Text.Json;
using Api.Database;
using Common.Identity;
using IntegrationTests.Championships;
using IntegrationTests.Fields;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Community;

/// <summary>The --seed step for the forum, on a database of its own. Also the only tests of the forum with the real Fields.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ForumSeedTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private NpgsqlDataSource _db = null!;
    private SeedFactory _api = null!;

    public async Task InitializeAsync()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        _db = NpgsqlDataSource.Create(connectionString);
        _api = new SeedFactory(connectionString, files.Settings, new FakeTimeProvider(new DateTimeOffset(2033, 5, 11, 15, 0, 0, TimeSpan.Zero)));
        await _api.Services.MigrateAllAsync(CancellationToken.None);
        await _api.Services.SeedAllAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _api.DisposeAsync();
        await _db.DisposeAsync();
        TestPools.Release();
    }

    [Fact]
    public async Task The_seed_should_show_every_state_of_the_forum()
    {
        var player = await ClientAsync("+994500000300");

        var start = await player.StartAsync();
        start.GetProperty("sections").EnumerateArray().Select(s => $"{TextOf(s, "section")} {TextOf(s, "topics")}")
            .ShouldBe(["Reviews 5", "Search 2", "Tactics 1", "About 2"]);
        start.GetProperty("popular").GetArrayLength().ShouldBe(5);
        TextOf(start.GetProperty("popular")[0], "title").ShouldBe("Yasamal Arena: yeni örtük?");
        var pinned = (await player.ListAsync("Reviews")).GetProperty("items")[0];
        (TextOf(pinned, "title"), pinned.GetProperty("isPinned").GetBoolean(), pinned.GetProperty("isOfficial").GetBoolean())
            .ShouldBe(("Rəy yazma qaydaları", true, true));
        var topic = await player.ReadAsync(start.GetProperty("popular")[0].GetProperty("id").GetGuid());
        topic.GetProperty("replies").EnumerateArray().Count(r => r.GetProperty("isHidden").GetBoolean()).ShouldBe(1);

        var admin = _api.ClientFor(Guid.NewGuid(), Roles.Admin);
        var complaints = await admin.ComplaintsAsync();
        complaints.GetProperty("openComplaints").GetInt32().ShouldBe(5);
        complaints.GetProperty("items").EnumerateArray().Select(c => $"{TextOf(c, "reason")} {TextOf(c, "complaints")}")
            .ShouldBe(["Insult 3", "Advertising 1", "FalseReview 1"]);
        var insult = await admin.MessageAsync(complaints.Ids(id: "messageId")[0]);
        TextOf(insult.GetProperty("topic"), "title").ShouldBe("Xətai Sport: hakim yox idi");
        insult.GetProperty("authorPast").GetProperty("hiddenMessages").GetInt32().ShouldBe(2);

        await (await ClientAsync("+994500000316")).PostTopicAsync().ShouldBeAsync("Community.WritingBanned");
    }

    /// <summary>The whole way with the real Access and Fields: one player can review one complex, another none.</summary>
    [Fact]
    public async Task One_seeded_player_should_be_able_to_review_and_one_not()
    {
        var (omar, gunel) = (await ClientAsync("+994500000300"), await ClientAsync("+994500000319"));
        (await ComplexesAsync(omar)).ShouldBe(["Nəsimi Park True", "Xətai Sport False", "Yasamal Arena False"]);
        (await ComplexesAsync(gunel)).ShouldBe(["Nəsimi Park False", "Xətai Sport False", "Yasamal Arena False"]);
        var (nesimi, xetai) = (Guid.Parse("5eed0000-0000-4000-8000-000000000002"), Guid.Parse("5eed0000-0000-4000-8000-000000000003"));

        await omar.PostTopicAsync("Yaxşı meydança", section: "Reviews", complexId: nesimi).ShouldBeAsync("Created");
        await omar.PostTopicAsync("Yaxşı meydança", section: "Reviews", complexId: xetai).ShouldBeAsync("Community.NotPlayedThere");
        await gunel.PostTopicAsync("Yaxşı meydança", section: "Reviews", complexId: nesimi).ShouldBeAsync("Community.NotPlayedThere");

        // A complex that is hidden is not in the picker and takes no reviews.
        await ScalarAsync($"UPDATE fields.complexes SET hidden_at = now(), hide_reason = 'Test' WHERE id = '{nesimi}'");
        (await ComplexesAsync(omar)).ShouldBe(["Xətai Sport False", "Yasamal Arena False"]);
        await omar.PostTopicAsync("Yaxşı meydança", section: "Reviews", complexId: nesimi).ShouldBeAsync("Community.ComplexNotFound");
    }

    [Fact]
    public async Task Another_seed_should_change_nothing_until_all_complaints_are_decided()
    {
        var before = await RowsAsync();
        await _api.Services.SeedAllAsync(CancellationToken.None);
        (await RowsAsync()).ShouldBe(before);

        var admin = _api.ClientFor(Guid.NewGuid(), Roles.Admin);
        var messages = (await admin.ComplaintsAsync()).Ids(id: "messageId");
        await admin.DecideAsync(messages[0], "HideAndBan").ShouldBeAsync("NoContent");
        await admin.DecideAsync(messages[1]).ShouldBeAsync("NoContent");
        await _api.Services.SeedAllAsync(CancellationToken.None);
        (await admin.ComplaintsAsync()).GetProperty("openComplaints").GetInt32().ShouldBe(1);
        await admin.DecideAsync(messages[2], "Reject").ShouldBeAsync("NoContent");

        _api.Clock.Advance(TimeSpan.FromDays(20));
        await _api.Services.SeedAllAsync(CancellationToken.None);

        var next = await admin.ComplaintsAsync();
        next.GetProperty("openComplaints").GetInt32().ShouldBe(5);
        next.Ids(id: "messageId").ShouldNotContain(id => messages.Contains(id));
        await (await ClientAsync("+994500000316")).PostTopicAsync().ShouldBeAsync("Community.WritingBanned");   // the ban is renewed
        (await (await ClientAsync("+994500000300")).StartAsync()).GetProperty("popular").GetArrayLength().ShouldBe(5);
    }

    private static async Task<List<string>> ComplexesAsync(HttpClient player) =>
    [
        .. (await JsonOf(await player.GetAsync($"{ForumCalls.Forum}/complexes"))).GetProperty("items").EnumerateArray()
            .Select(c => $"{TextOf(c, "name")} {c.GetProperty("canReview").GetBoolean()}"),
    ];

    private async Task<HttpClient> ClientAsync(string phone) =>
        _api.ClientFor((Guid)(await ScalarAsync($"SELECT id FROM identity.users WHERE phone = '{phone}'"))!, Roles.Player);

    private async Task<string> RowsAsync() => (string)(await ScalarAsync("""
        SELECT concat_ws(' ',
            (SELECT md5(string_agg(t::text, '' ORDER BY id)) FROM community.topics t),
            (SELECT md5(string_agg(m::text, '' ORDER BY id)) FROM community.messages m),
            (SELECT md5(string_agg(l::text, '' ORDER BY l::text)) FROM community.likes l),
            (SELECT md5(string_agg(c::text, '' ORDER BY c::text)) FROM community.complaints c),
            (SELECT md5(string_agg(b::text, '' ORDER BY player_id)) FROM community.writing_bans b))
        """))!;

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var command = _db.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }
}
