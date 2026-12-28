using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Access;
using Matches;
using Matches.Contracts;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Matches;

/// <summary>Test subscriber, see <see cref="Bookings.BookingEventsHandler"/>.</summary>
public static class ResultEventsHandler
{
    private static readonly ConcurrentQueue<MatchResultFinalizedV1> Received = new();

    public static void Handle(MatchResultFinalizedV1 message) => Received.Enqueue(message);

    internal static IReadOnlyList<MatchResultFinalizedV1> For(Guid matchId) => [.. Received.Where(e => e.MatchId == matchId)];

    internal static async Task<MatchResultFinalizedV1> WaitForAsync(Guid matchId)
    {
        for (var i = 0; i < 400 && For(matchId).Count == 0; i++)
        {
            await Task.Delay(25);
        }

        return For(matchId).ShouldHaveSingleItem();
    }
}

/// <summary>A match that is over. The first player of a side is its captain.</summary>
internal sealed record PlayedMatch(TestMatch Match, IReadOnlyList<TestPlayer> A, IReadOnlyList<TestPlayer> B)
{
    public Guid Id => Match.Id;

    public DateTimeOffset End => Match.Start.AddHours(1);

    public IEnumerable<TestPlayer> Everybody => A.Concat(B);
}

/// <summary>Matches with sides and entries on top of <see cref="AccessHarness"/>. Entries are written as rows: the scanner has its own tests.</summary>
internal sealed class ResultHarness(PostgresFixture postgres, Dictionary<string, string?>? settings = null) : IAsyncDisposable
{
    public AccessHarness Access { get; } = new(postgres, settings);

    public MatchHarness Matches => Access.Matches;

    public TestStaff Staff { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Access.InitializeAsync();
        Staff = await Access.StaffAsync();
    }

    public ValueTask DisposeAsync() => Access.DisposeAsync();

    // ---- a match ----

    /// <summary>Played to the end, everybody entered by QR, unless <paramref name="entered"/> says otherwise.</summary>
    public async Task<PlayedMatch> PlayedAsync(
        int perSide = 2,
        Func<PlayedMatch, IEnumerable<TestPlayer>>? entered = null,
        IReadOnlyList<TestPlayer>? sideA = null,
        IReadOnlyList<TestPlayer>? sideB = null)
    {
        var match = await SplitAsync(perSide, sideA, sideB);
        foreach (var player in entered?.Invoke(match) ?? match.Everybody)
        {
            await EnterAsync(match.Match, player);
        }

        await FinishAsync(match.Match);
        return match;
    }

    /// <summary>With confirmed sides, on the day of the match.</summary>
    public async Task<PlayedMatch> SplitAsync(
        int perSide = 2, IReadOnlyList<TestPlayer>? sideA = null, IReadOnlyList<TestPlayer>? sideB = null)
    {
        var a = sideA ?? await PlayersAsync(perSide);
        var b = sideB ?? await PlayersAsync(perSide);
        var match = await Matches.MatchAsync(a[0], Matches.Now.AddDays(2), field: Access.FieldId);
        foreach (var player in a.Skip(1).Concat(b))
        {
            Matches.Clock.Advance(TimeSpan.FromSeconds(1));   // who joined first is known
            await JsonOf(await JoinAsync(player, match));
        }

        Matches.Clock.SetUtcNow(match.Start.AddMinutes(-10));
        await JsonOf(await a[0].Http.PutAsJsonAsync($"{MatchesUrl}/{match.Id}/split", new
        {
            sideA = a.Select(p => p.Id), sideB = b.Select(p => p.Id), captainB = b[0].Id,
        }));
        return new PlayedMatch(match, a, b);
    }

    private async Task<IReadOnlyList<TestPlayer>> PlayersAsync(int count)
    {
        var players = new List<TestPlayer>();
        while (players.Count < count)
        {
            players.Add(await Matches.PlayerAsync());
        }

        return players;
    }

    public async Task EnterAsync(TestMatch match, TestPlayer player, string method = "Qr")
    {
        var ticket = $"SELECT id FROM access.tickets WHERE match_id = '{match.Id}' AND player_id = '{player.Id}'";
        for (var i = 0; i < 400 && await Matches.ScalarAsync<long>($"SELECT count(*) FROM ({ticket}) t") == 0; i++)
        {
            await Task.Delay(25);   // its event travels after the commit
        }

        await Matches.ExecuteAsync($"""
            INSERT INTO access.check_ins (id, match_id, booking_id, complex_id, field_id, player_id, ticket_id, method, status,
                is_repeat, is_offline, manual_reason, staff_id, scanned_at, decided_at)
            VALUES (gen_random_uuid(), '{match.Id}', '{match.BookingId}', '{Access.Complex.Id}', '{match.FieldId}', '{player.Id}',
                {(method == "Qr" ? $"({ticket} LIMIT 1)" : "NULL")}, '{method}', 'Confirmed', false, false,
                {(method == "Qr" ? "NULL" : "'PhoneOff'")}, '{Staff.Id}', '{match.Start:O}', '{match.Start:O}')
            """);
    }

    /// <summary>The booking ends a minute late, as its timer does.</summary>
    public async Task FinishAsync(TestMatch match)
    {
        Matches.Clock.SetUtcNow(match.Start.AddHours(1).AddMinutes(1));
        await Matches.BookingEndedAsync(match);
        for (var i = 0; i < 400; i++)
        {
            if (await Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.results WHERE match_id = '{match.Id}'") == 1)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new ShouldAssertException("The match has no result row.");
    }

    // ---- the result ----

    public static Task<HttpResponseMessage> ScoreAsync(TestPlayer player, PlayedMatch match, int a, int b) =>
        player.Http.PostAsJsonAsync($"{MatchesUrl}/{match.Id}/score", new { scoreA = a, scoreB = b });

    public static Task<HttpResponseMessage> GetResultAsync(TestPlayer player, PlayedMatch match) =>
        player.Http.GetAsync($"{MatchesUrl}/{match.Id}/result");

    public static async Task<JsonElement> ResultAsync(TestPlayer player, PlayedMatch match) =>
        await JsonOf(await GetResultAsync(player, match));

    /// <summary>Both captains send the same score.</summary>
    public static async Task AgreeAsync(PlayedMatch match, int a = 5, int b = 3)
    {
        await JsonOf(await ScoreAsync(match.A[0], match, a, b));
        await JsonOf(await ScoreAsync(match.B[0], match, a, b));
    }

    /// <summary>State, source and score in one line: "Accepted/Agreed 5:3".</summary>
    public Task<string> StateAsync(PlayedMatch match) => Matches.ScalarAsync<string>($"""
        SELECT concat_ws(' ', status || coalesce('/' || source, ''), score_a || ':' || score_b) FROM matches.results WHERE match_id = '{match.Id}'
        """);

    public Task NoResultTimerAsync(PlayedMatch match) => Matches.SendAsync(new MatchesModule.NoResult(match.Id));

    public Task ScoreTimeoutTimerAsync(PlayedMatch match) => Matches.SendAsync(new MatchesModule.ScoreTimeout(match.Id));

    public Task ResultFinalTimerAsync(PlayedMatch match) => Matches.SendAsync(new MatchesModule.ResultFinal(match.Id));

    /// <summary>24 hours after everything that can happen to an accepted score, and the event for the rating.</summary>
    public async Task<MatchResultFinalizedV1> FinalizeAsync(PlayedMatch match)
    {
        Matches.Clock.Advance(TimeSpan.FromHours(24).Add(TimeSpan.FromMinutes(1)));
        await ResultFinalTimerAsync(match);
        return await ResultEventsHandler.WaitForAsync(match.Id);
    }

    /// <summary>Lines of the rating log for a match, "Match +12", by player. Waits until there are so many.</summary>
    public async Task<Dictionary<Guid, string>> RatingLinesAsync(Guid matchId, int count)
    {
        for (var i = 0; i < 400 && await Matches.ScalarAsync<long>(
                 $"SELECT count(*) FROM players.rating_changes WHERE match_id = '{matchId}'") < count; i++)
        {
            await Task.Delay(25);
        }

        await using var command = Matches.Db.CreateCommand(
            $"SELECT player_id, kind || ' ' || delta FROM players.rating_changes WHERE match_id = '{matchId}'");
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new Dictionary<Guid, string>();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetGuid(0), reader.GetString(1));
        }

        lines.Count.ShouldBe(count);
        return lines;
    }

    public Task<int> RatingAsync(TestPlayer player) =>
        Matches.ScalarAsync<int>($"SELECT rating FROM players.players WHERE id = '{player.Id}'");

    /// <summary>When the scheduled messages of this kind are due.</summary>
    public async Task<DateTimeOffset[]> TimersAsync(string message, Guid matchId)
    {
        await using var command = Matches.Db.CreateCommand($"""
            SELECT execution_time FROM wolverine.wolverine_incoming_envelopes
            WHERE status = 'Scheduled' AND message_type LIKE '%{message}' AND position('{matchId}'::bytea IN body) > 0
            ORDER BY execution_time
            """);
        await using var reader = await command.ExecuteReaderAsync();
        var due = new List<DateTimeOffset>();
        while (await reader.ReadAsync())
        {
            due.Add(reader.GetFieldValue<DateTimeOffset>(0));
        }

        return [.. due];
    }
}
