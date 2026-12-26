using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Access.AccessHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Access;

/// <summary>S-01b: entries made without internet and sent later.</summary>
[Collection(PostgresCollection.Name)]
public sealed class OfflineEntriesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AccessHarness _harness = new(postgres);
    private TestStaff _staff = null!;

    private DateTimeOffset Now => _harness.Matches.Now;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _staff = await _harness.StaffAsync();
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Entries_should_be_judged_for_the_moment_they_were_made()
    {
        var (player, manual) = (await _harness.PlayerAsync(), await _harness.PlayerAsync());
        var match = await _harness.MatchAsync(player, manual);
        var at = match.Start.AddMinutes(-5);
        var qr = await QrAsync(player, match, at);
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(5));

        var answers = await SendAsync(qr, ByHand(manual, match, at.AddMinutes(1)));

        answers.ShouldBe(["Entered", "Entered"]);
        (await TicketViewAsync(player, match)).GetProperty("enteredAt").GetDateTimeOffset().ShouldBe(at);
        (await _harness.Matches.ScalarAsync<string>(
            $"SELECT string_agg(method || ':' || is_offline || ':' || is_repeat, ',' ORDER BY scanned_at) FROM access.check_ins WHERE match_id = '{match.Id}'"))
            .ShouldBe("Qr:true:false,Manual:true:false");
    }

    [Fact]
    public async Task One_refused_entry_should_not_stop_the_others_and_every_reason_should_have_its_code()
    {
        var (player, leaver, faceless) = (await _harness.PlayerAsync(), await _harness.PlayerAsync(), await _harness.PlayerAsync(hasPhoto: false));
        var match = await _harness.MatchAsync(player, leaver);
        await JsonOf(await JoinAsync(faceless, match));
        await TicketViewAsync(faceless, match, "NoPhoto");
        await JsonOf(await LeaveAsync(leaver, match));
        await TicketViewAsync(leaver, match, "Revoked");
        var at = match.Start.AddMinutes(5);
        _harness.Matches.Clock.SetUtcNow(match.Start.AddMinutes(30));

        var answers = await SendAsync(
            await QrAsync(player, match, at) with { code = "00000000" },
            await QrAsync(player, match, at) with { enteredAt = at.AddMinutes(1) },
            ByHand(leaver, match, at),
            ByHand(faceless, match, at),
            ByHand(await _harness.PlayerAsync(), match, at),
            ByHand(player, match with { Id = Guid.NewGuid() }, at),
            ByHand(player, match, match.Start.AddMinutes(-31)),
            ByHand(player, match, Now.AddMinutes(2)),
            ByHand(player, match, Now.AddHours(-24).AddSeconds(-1)),
            await QrAsync(player, match, at));

        answers.ShouldBe(
        [
            "Access.CodeExpired", "Access.CodeExpired", "Access.TicketRevoked", "Access.PhotoMissing", "Access.PlayerNotInMatch",
            "Access.MatchNotFound", "Access.TooEarly", "Access.InvalidTime", "Access.TooOld", "Entered",
        ]);
        (await _harness.EntriesAsync(match, player)).ShouldBe(1);
    }

    /// <summary>The server learned about the leave later than the gate: the player was in.</summary>
    [Fact]
    public async Task A_player_who_left_after_the_entry_should_count_as_entered()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        var before = await QrAsync(player, match, match.Start.AddMinutes(-20));
        var after = await QrAsync(player, match, match.Start.AddMinutes(-5));
        _harness.OpenEntry(match);
        await JsonOf(await LeaveAsync(player, match));
        await TicketViewAsync(player, match, "Revoked");
        _harness.Matches.Clock.SetUtcNow(match.Start);

        (await SendAsync(after, before)).ShouldBe(["Access.TicketRevoked", "Entered"]);
    }

    [Fact]
    public async Task The_same_batch_sent_many_times_at_once_should_be_saved_once()
    {
        var players = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _harness.PlayerAsync()));
        var match = await _harness.MatchAsync(players);
        _harness.OpenEntry(match);
        var batch = await Task.WhenAll(players.Select(p => QrAsync(p, match, Now)));

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => SendAsync(i % 2 == 0 ? batch : [.. batch.Reverse()])));

        answers.ShouldAllBe(a => a.All(r => r == "Entered"));
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM access.check_ins WHERE match_id = '{match.Id}'")).ShouldBe(5);
        (await SendAsync(batch[0] with { enteredAt = Now.AddSeconds(1) })).ShouldBe(["Access.RequestIdReused"]);
    }

    [Fact]
    public async Task A_second_phone_should_leave_a_line_and_not_a_second_entry()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var offline = await QrAsync(match.Captain, match, Now);
        await _harness.EnterAsync(_staff, match.Captain, match);

        (await SendAsync(offline)).ShouldBe(["EnteredAgain"]);
        (await SendAsync(offline)).ShouldBe(["EnteredAgain"]);

        (await _harness.EntriesAsync(match, match.Captain)).ShouldBe(1);
        (await _harness.EntriesAsync(match, match.Captain, repeats: true)).ShouldBe(1);
    }

    [Fact]
    public async Task A_removed_person_and_another_complex_should_send_nothing()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var entry = await QrAsync(match.Captain, match, Now);
        var stranger = await _harness.StrangerAsync();
        var theirs = (await JsonOf(await stranger.Http.GetAsync($"{Scanner}/complexes"))).GetProperty("items")[0].GetProperty("id").GetGuid();

        await ShouldFailAsync(await PostAsync(stranger, _harness.Complex.Id, entry), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        ResultsOf(await JsonOf(await PostAsync(stranger, theirs, entry))).ShouldBe(["Access.WrongComplex"]);
        await _harness.RemoveStaffAsync(_staff);
        await ShouldFailAsync(await PostAsync(_staff, _harness.Complex.Id, entry), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        (await PostAsync(new TestStaff(default, default, "", match.Captain.Http), _harness.Complex.Id, entry))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _harness.EntriesAsync(match, match.Captain)).ShouldBe(0);
    }

    [Fact]
    public async Task A_bad_batch_should_be_refused_as_a_whole()
    {
        var match = await _harness.MatchAsync();
        var good = ByHand(match.Captain, match, Now);

        (await BadAsync()).ShouldBe("Validation.Entries");
        (await BadAsync([.. Enumerable.Repeat(good, 201)])).ShouldBe("Validation.Entries");
        (await BadAsync(good, good with { requestId = Guid.Empty })).ShouldBe("Validation.Entries");
        (await BadAsync(good with { code = "12345678" })).ShouldBe("Validation.Entries");
        (await BadAsync(good with { reason = null })).ShouldBe("Validation.Entries");
        (await BadAsync(good with { reason = null, code = "123" })).ShouldBe("Validation.Entries");
        (await BadAsync(good with { reason = "Other" })).ShouldStartWith("Validation.");

        async Task<string> BadAsync(params OfflineEntry[] entries)
        {
            var response = await PostAsync(_staff, _harness.Complex.Id, entries);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            return await CodeOf(response);
        }
    }

    // ---- helpers ----

#pragma warning disable IDE1006 // the names of the JSON body
    private sealed record OfflineEntry(
        Guid requestId, Guid matchId, Guid playerId, DateTimeOffset enteredAt, string? code, string? reason, string? comment = null);
#pragma warning restore IDE1006

    private static async Task<OfflineEntry> QrAsync(TestPlayer player, TestMatch match, DateTimeOffset at) =>
        new(Guid.NewGuid(), match.Id, player.Id, at, (await TicketAsync(player, match)).CodeAt(at), null);

    private static OfflineEntry ByHand(TestPlayer player, TestMatch match, DateTimeOffset at) =>
        new(Guid.NewGuid(), match.Id, player.Id, at, null, "PhoneOff");

    private static Task<HttpResponseMessage> PostAsync(TestStaff staff, Guid complexId, params OfflineEntry[] entries) =>
        staff.Http.PostAsJsonAsync($"{Scanner}/offline-entries", new { complexId, entries });

    /// <summary>The result of every entry, or the code when it was refused.</summary>
    private async Task<string[]> SendAsync(params OfflineEntry[] entries) =>
        ResultsOf(await JsonOf(await PostAsync(_staff, _harness.Complex.Id, entries)));

    private static string[] ResultsOf(JsonElement json) =>
        [.. json.GetProperty("results").EnumerateArray().Select(r => TextOf(r, "result") == "Refused" ? TextOf(r, "code") : TextOf(r, "result"))];
}
