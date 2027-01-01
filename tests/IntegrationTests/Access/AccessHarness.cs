using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Fields.Contracts;
using IntegrationTests.Matches;
using OtpNet;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Access;

/// <param name="Http">Signed in with the role Staff.</param>
internal sealed record TestStaff(Guid Id, Guid UserId, string Phone, HttpClient Http);

/// <summary>What the phone of a player keeps: it counts the codes itself.</summary>
internal sealed record PhoneTicket(Guid Id, string Secret)
{
    public string CodeAt(DateTimeOffset at) =>
        new Totp(Base32Encoding.ToBytes(Secret), 15, OtpHashMode.Sha1, 8).ComputeTotp(at.UtcDateTime);

    public string QrAt(DateTimeOffset at) => $"OYNA1.{Id}.{CodeAt(at)}";
}

/// <summary>A complex with one field, an owner and staff on top of <see cref="MatchHarness"/>.</summary>
internal sealed class AccessHarness(PostgresFixture postgres, Dictionary<string, string?>? settings = null) : IAsyncDisposable
{
    public const string Scanner = "/api/v1/scanner";

    private Guid _ownerId;

    public MatchHarness Matches { get; } = new(postgres, settings);

    public Guid FieldId { get; } = Guid.NewGuid();

    public ComplexCard Complex { get; private set; } = null!;

    public HttpClient Owner { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Complex = new ComplexCard(Guid.NewGuid(), "Yasamal Arena", "Küç. 1", [new ComplexField(FieldId, "Meydança №1", "5x5", 1)]);
        (_ownerId, _) = await UserAsync();
        Matches.Api.Fields.Owned[_ownerId] = [Complex];
        Owner = Matches.Api.ClientFor(_ownerId, Roles.Owner);
    }

    public ValueTask DisposeAsync() => Matches.DisposeAsync();

    // ---- people ----

    public async Task<TestStaff> StaffAsync(string role = "Scanner", TestPlayer? who = null, ComplexCard? complex = null)
    {
        var (userId, phone) = await UserAsync(who?.Id);
        var added = await JsonOf(await Owner.PostAsJsonAsync(
            "/api/v1/owner/staff", new { complexId = (complex ?? Complex).Id, phone, name = "Vüqar", role }));
        return new TestStaff(added.GetProperty("id").GetGuid(), userId, phone, Matches.Api.ClientFor(userId, Roles.Staff));
    }

    /// <summary>Staff of a complex of another owner.</summary>
    public async Task<TestStaff> StrangerAsync()
    {
        var (owner, _) = await UserAsync();
        var complex = new ComplexCard(Guid.NewGuid(), "Park", "Küç. 2", []);
        Matches.Api.Fields.Owned[owner] = [complex];
        var (userId, phone) = await UserAsync();
        var added = await JsonOf(await Matches.Api.ClientFor(owner, Roles.Owner).PostAsJsonAsync(
            "/api/v1/owner/staff", new { complexId = complex.Id, phone, name = "Rəşad", role = "Scanner" }));
        return new TestStaff(added.GetProperty("id").GetGuid(), userId, phone, Matches.Api.ClientFor(userId, Roles.Staff));
    }

    public Task RemoveStaffAsync(TestStaff staff) => Owner.DeleteAsync($"/api/v1/owner/staff/{staff.Id}");

    public async Task<TestPlayer> PlayerAsync(bool hasPhoto = true)
    {
        var player = await Matches.PlayerAsync();
        if (hasPhoto)
        {
            await PhotoOf(player);
        }

        return player;
    }

    /// <summary>Only the row: tests that need the file use the real upload.</summary>
    public Task PhotoOf(TestPlayer player) => Matches.ExecuteAsync(
        $"UPDATE players.players SET photo_key = 'x', photo_type = 'image/png', selfie_status = 'ManualReview', selfie_updated_at = now() WHERE id = '{player.Id}'");

    // ---- matches ----

    /// <summary>A match at the complex with the captain and <paramref name="players"/>, all with a ticket.</summary>
    public async Task<TestMatch> MatchAsync(params TestPlayer[] players) => await MatchAtAsync(Matches.Now.AddDays(5), players);

    public async Task<TestMatch> MatchAtAsync(DateTimeOffset start, params TestPlayer[] players)
    {
        var match = await Matches.MatchAsync(await PlayerAsync(), start, field: FieldId);
        foreach (var player in players)
        {
            await JsonOf(await JoinAsync(player, match));
            await TicketAsync(player, match);
        }

        await TicketAsync(match.Captain, match);
        return match;
    }

    /// <summary>10 minutes before the start: the entry is open.</summary>
    public void OpenEntry(TestMatch match) => Matches.Clock.SetUtcNow(match.Start.AddMinutes(-10));

    public static Task<HttpResponseMessage> GetTicketAsync(TestPlayer player, TestMatch match) =>
        player.Http.GetAsync($"{MatchesUrl}/{match.Id}/ticket");

    /// <summary>The ticket as soon as its event has arrived.</summary>
    public static async Task<JsonElement> TicketViewAsync(TestPlayer player, TestMatch match, string status = "Active")
    {
        var last = string.Empty;
        for (var i = 0; i < 400; i++)
        {
            var response = await GetTicketAsync(player, match);
            if (response.IsSuccessStatusCode)
            {
                var ticket = await JsonOf(response);
                last = TextOf(ticket, "status");
                if (last == status)
                {
                    return ticket;
                }
            }
            else
            {
                last = await CodeOf(response);
            }

            await Task.Delay(25);
        }

        throw new ShouldAssertException($"The ticket is {last} and not {status}.");
    }

    public static async Task<PhoneTicket> TicketAsync(TestPlayer player, TestMatch match)
    {
        var ticket = await TicketViewAsync(player, match);
        return new PhoneTicket(ticket.GetProperty("id").GetGuid(), TextOf(ticket.GetProperty("code"), "secret"));
    }

    // ---- the scanner ----

    public Task<HttpResponseMessage> ScanAsync(TestStaff staff, string code, Guid? requestId = null, Guid? complexId = null) =>
        staff.Http.PostAsJsonAsync($"{Scanner}/scans", new { requestId = requestId ?? Guid.NewGuid(), complexId = complexId ?? Complex.Id, code });

    public async Task<HttpResponseMessage> ScanAsync(TestStaff staff, TestPlayer player, TestMatch match) =>
        await ScanAsync(staff, (await TicketAsync(player, match)).QrAt(Matches.Now));

    /// <summary>Scans a good ticket and returns the check-in.</summary>
    public async Task<Guid> ScannedAsync(TestStaff staff, TestPlayer player, TestMatch match) =>
        (await JsonOf(await ScanAsync(staff, player, match))).GetProperty("checkInId").GetGuid();

    public static Task<HttpResponseMessage> DecideAsync(TestStaff staff, Guid checkInId, string decision = "confirm") =>
        staff.Http.PostAsync($"{Scanner}/check-ins/{checkInId}/{decision}", null);

    public async Task EnterAsync(TestStaff staff, TestPlayer player, TestMatch match) =>
        await JsonOf(await DecideAsync(staff, await ScannedAsync(staff, player, match)));

    public static Task<HttpResponseMessage> ByHandAsync(
        TestStaff staff, TestPlayer player, TestMatch match, string reason = "PhoneOff", string? comment = null, Guid? requestId = null) =>
        staff.Http.PostAsJsonAsync($"{Scanner}/manual-entries", new
        {
            requestId = requestId ?? Guid.NewGuid(), matchId = match.Id, playerId = player.Id, reason, comment,
        });

    public Task<HttpResponseMessage> DayAsync(TestStaff staff, string route = "matches", Guid? complexId = null) =>
        staff.Http.GetAsync($"{Scanner}/complexes/{complexId ?? Complex.Id}/{route}");

    public Task<long> EntriesAsync(TestMatch match, TestPlayer player, bool repeats = false) => Matches.ScalarAsync<long>(
        $"SELECT count(*) FROM access.check_ins WHERE match_id = '{match.Id}' AND player_id = '{player.Id}' AND status = 'Confirmed' AND is_repeat = {repeats}");

    // ---- users ----

    public async Task<(Guid Id, string Phone)> UserAsync(Guid? id = null)
    {
        var userId = id ?? Guid.NewGuid();
        var phone = TestSecrets.NewPhone();
        await Matches.ExecuteAsync(
            $"INSERT INTO identity.users (id, phone, status, created_at, session_version) VALUES ('{userId}', '{phone}', 'Active', now(), 1)");
        return (userId, phone);
    }
}
