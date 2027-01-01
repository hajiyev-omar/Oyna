using System.Net;
using System.Net.Http.Json;
using Bookings.Contracts;
using Championships.Contracts;
using Common.Identity;
using Fields.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Wolverine;

namespace IntegrationTests.Bookings;

/// <summary>T12 and T13: the hours of the games of championships, by messages as Championships sends them.</summary>
[Collection(PostgresCollection.Name)]
public sealed class GameSlotTests : IAsyncLifetime
{
    private const int Rounds = 10;

    private static readonly DateTimeOffset Now = new(2039, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly PostgresFixture _postgres;
    private readonly ApiFactory _api;

    public GameSlotTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _api = new ApiFactory(
            postgres, new() { ["RateLimiting:SlotHoldsPerMinute"] = "100000" }, clock: new FakeTimeProvider(Now));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_game_should_take_an_hour_that_nobody_else_can_hold()
    {
        var (game, field, at) = (Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));

        await RequestAsync(game, 1, field, at);

        (await BookingsAsync(field)).ShouldBe("Championship Confirmed");
        (await HoldAsync(field, at.AddMinutes(30))).ShouldBe(HttpStatusCode.Conflict);
        (await HoldAsync(field, at.AddHours(1))).ShouldBe(HttpStatusCode.Created);
        (await GameSlotEventsHandler.WaitForAsync(game, 1)).ShouldBe(["1 Taken"]);
        (await ScalarAsync($"""
            SELECT count(*) FROM wolverine.wolverine_incoming_envelopes e JOIN bookings.game_slots s ON s.game_id = '{game}'
            WHERE e.message_type LIKE '%BookingEnded%' AND position(convert_to(s.booking_id::text, 'UTF8') in e.body) > 0
            """)).ShouldBe(1L);
    }

    [Fact]
    public async Task A_move_should_free_the_old_hour_also_when_the_two_overlap()
    {
        var (game, field, other, at) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));
        await RequestAsync(game, 1, field, at);

        await RequestAsync(game, 2, field, at.AddMinutes(30));
        (await BookingsAsync(field)).ShouldBe("Championship Cancelled, Championship Confirmed");
        (await HoldAsync(field, at.AddMinutes(-30))).ShouldBe(HttpStatusCode.Created);

        await RequestAsync(game, 3, other, at);
        (await HoldAsync(field, at.AddMinutes(30))).ShouldBe(HttpStatusCode.Created);
        (await BookingsAsync(other)).ShouldBe("Championship Confirmed");
    }

    [Fact]
    public async Task A_refused_move_should_keep_the_old_hour()
    {
        var (game, field, busy, at) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));
        await RequestAsync(game, 1, field, at);
        (await HoldAsync(busy, at)).ShouldBe(HttpStatusCode.Created);

        await RequestAsync(game, 2, busy, at);
        _api.Fields.Status = SlotQuoteStatus.OutsideOpeningHours;
        await RequestAsync(game, 3, Guid.NewGuid(), at);
        _api.Fields.Status = SlotQuoteStatus.Available;

        (await GameSlotEventsHandler.WaitForAsync(game, 3)).ShouldBe(["1 Taken", "2 SlotTaken", "3 OutsideOpeningHours"], ignoreOrder: true);
        (await BookingsAsync(field)).ShouldBe("Championship Confirmed");
        await ReleaseAsync(game, 4);
        (await BookingsAsync(field)).ShouldBe("Championship Cancelled");
    }

    [Fact]
    public async Task A_game_should_not_get_an_hour_that_the_owner_has_closed()
    {
        var (game, field, at) = (Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));
        await ScalarAsync($"""
            INSERT INTO bookings.closings (id, field_id, period, reason, created_by, created_at)
            VALUES (gen_random_uuid(), '{field}', tstzrange('{at.AddMinutes(30):O}', '{at.AddHours(5):O}'),
                'Repair', gen_random_uuid(), now()) RETURNING 1
            """);

        await RequestAsync(game, 1, field, at);
        await RequestAsync(game, 2, field, at.AddMinutes(-30));

        (await GameSlotEventsHandler.WaitForAsync(game, 2)).ShouldBe(["1 SlotTaken", "2 Taken"], ignoreOrder: true);
        (await BookingsAsync(field)).ShouldBe("Championship Confirmed");
    }

    [Fact]
    public async Task Repeated_and_late_messages_should_do_nothing()
    {
        var (game, field, at) = (Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));
        await RequestAsync(game, 2, field, at);
        await RequestAsync(game, 2, field, at);
        await RequestAsync(game, 1, Guid.NewGuid(), at);
        await ReleaseAsync(game, 1);
        (await BookingsAsync(field)).ShouldBe("Championship Confirmed");
        (await GameSlotEventsHandler.WaitForAsync(game, 1)).ShouldBe(["2 Taken"]);

        // The cancellation overtakes the request.
        var (late, free) = (Guid.NewGuid(), Guid.NewGuid());
        await ReleaseAsync(late, 2);
        await RequestAsync(late, 1, free, at);
        (await BookingsAsync(free)).ShouldBe(string.Empty);
    }

    [Fact]
    public async Task An_overdue_hold_should_not_stop_a_game()
    {
        var (game, field, at) = (Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2));
        (await HoldAsync(field, at)).ShouldBe(HttpStatusCode.Created);
        await ScalarAsync($"UPDATE bookings.bookings SET hold_expires_at = '{Now.AddMinutes(-1):O}' WHERE field_id = '{field}' RETURNING 1");

        await RequestAsync(game, 1, field, at);

        (await BookingsAsync(field)).ShouldBe("Championship Confirmed, Match Expired");
    }

    [Fact]
    public async Task Games_and_players_at_once_should_give_the_hour_to_one()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var (field, at) = (Guid.NewGuid(), Now.AddDays(3 + round));
            Guid[] games = [.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())];

            var holding = Enumerable.Range(0, 5).Select(_ => HoldAsync(field, at)).ToList();
            await Task.WhenAll(games.Select(g => RequestAsync(g, 1, field, at)));
            var holds = (await Task.WhenAll(holding)).Count(s => s == HttpStatusCode.Created);

            var taken = 0;
            foreach (var game in games)
            {
                taken += (await GameSlotEventsHandler.WaitForAsync(game, 1)).ShouldHaveSingleItem() == "1 Taken" ? 1 : 0;
            }

            (holds + taken).ShouldBe(1);
            (await ScalarAsync($"SELECT count(*) FROM bookings.bookings WHERE field_id = '{field}'")).ShouldBe(1L);
        }
    }

    [Fact]
    public async Task A_move_against_a_cancellation_should_leave_no_hour()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var (game, field, other, at) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(3));
            await RequestAsync(game, 1, field, at);

            await Task.WhenAll(RequestAsync(game, 2, other, at), ReleaseAsync(game, 3), RequestAsync(game, 2, other, at));

            (await ScalarAsync($"""
                SELECT count(*) FROM bookings.bookings WHERE field_id IN ('{field}', '{other}') AND status <> 'Cancelled'
                """)).ShouldBe(0L);
        }
    }

    [Fact]
    public async Task Hours_of_games_should_not_count_on_the_dashboard()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingsQueries>();
        var before = await bookings.GetStatsAsync(Now, CancellationToken.None);

        await RequestAsync(Guid.NewGuid(), 1, Guid.NewGuid(), Now.AddHours(3));

        (await bookings.GetStatsAsync(Now, CancellationToken.None)).TurnoverMinor.ShouldBe(before.TurnoverMinor);
    }

    private Task RequestAsync(Guid game, long number, Guid field, DateTimeOffset at) => SendAsync(
        new GameSlotRequestedV1(Guid.NewGuid(), Now, number, game, field, at, at.AddHours(1)));

    private Task ReleaseAsync(Guid game, long number) => SendAsync(new GameSlotReleasedV1(Guid.NewGuid(), Now, number, game));

    private Task SendAsync(object message) => _api.Services.GetRequiredService<IMessageBus>().InvokeAsync(message);

    private async Task<HttpStatusCode> HoldAsync(Guid field, DateTimeOffset at)
    {
        var response = await _api.ClientFor(Guid.NewGuid(), Roles.Player).PostAsJsonAsync(
            "/api/v1/bookings/holds", new { requestId = Guid.NewGuid(), fieldId = field, startsAt = at, endsAt = at.AddHours(1) });
        return response.StatusCode;
    }

    private async Task<string> BookingsAsync(Guid field) => (string)(await ScalarAsync(
        $"SELECT coalesce(string_agg(kind || ' ' || status, ', ' ORDER BY kind, status), '') FROM bookings.bookings WHERE field_id = '{field}'"))!;

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }
}
