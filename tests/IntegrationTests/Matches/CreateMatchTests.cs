using System.Net;
using System.Text.Json;
using IntegrationTests.Bookings;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Matches;

/// <summary>From a hold to a match and to the end of both: docs/api/matches.yaml and part A of the core document.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CreateMatchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly MatchHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- creating ----

    [Fact]
    public async Task A_match_should_copy_the_hold_and_the_settings_and_confirm_the_booking()
    {
        var captain = await _harness.PlayerAsync(1540, name: "Ömər");
        var start = _harness.Now.AddDays(2);
        var booking = await _harness.HoldAsync(captain, start);

        var response = await PostMatchAsync(captain, booking, "OpenByRequest", 1200, 1600, "Goalkeeper");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var match = await JsonOf(response);
        response.Headers.Location!.ToString().ShouldBe($"{MatchesUrl}/{TextOf(match, "id")}");
        (TextOf(match, "status"), TextOf(match, "access"), TextOf(match, "neededPosition")).ShouldBe(("Active", "OpenByRequest", "Goalkeeper"));
        (TextOf(match, "ratingMin"), TextOf(match, "ratingMax")).ShouldBe(("1200", "1600"));
        (TextOf(match, "capacity"), TextOf(match, "takenSeats"), TextOf(match, "priceMinor")).ShouldBe(("10", "1", "6000"));
        match.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(start);
        match.GetProperty("endsAt").GetDateTimeOffset().ShouldBe(start.AddHours(1));
        match.GetProperty("freeLeaveUntil").GetDateTimeOffset().ShouldBe(start.AddHours(-24));
        match.GetProperty("entryOpensAt").GetDateTimeOffset().ShouldBe(start.AddMinutes(-30));
        match.GetProperty("gathering").GetProperty("deadline").GetDateTimeOffset().ShouldBe(start.AddHours(-3));
        match.GetProperty("field").GetProperty("complexName").GetString().ShouldBe("Test Arena");
        match.GetProperty("field").GetProperty("latitude").GetDouble().ShouldBe(40.38);
        match.GetProperty("split").ValueKind.ShouldBe(JsonValueKind.Null);
        var player = match.GetProperty("players").EnumerateArray().ShouldHaveSingleItem();
        player.GetRawText().ShouldBe(
            $$"""{"id":"{{captain.Id}}","name":"Ömər","position":"Forward","rating":1540,"isNew":false,"seatNo":1,"isCaptain":true,"isWrittenIn":false}""");
        match.GetProperty("me").GetRawText().ShouldBe(
            """{"membership":"Member","isCaptain":true,"requestCount":0,"canCancel":true,"ratingFits":true,"positionFits":false}""");

        await _harness.WaitForBookingAsync(booking, "Confirmed");
        (await _harness.ScalarAsync<long>($"SELECT version FROM bookings.bookings WHERE id = '{booking}'")).ShouldBe(2);
        (await captain.Http.GetAsync($"{Holds}/current")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("5x5", 10)]
    [InlineData("7x7", 14)]
    [InlineData("11x11", 22)]
    public async Task The_places_should_come_from_the_format(string format, int places)
    {
        _harness.Api.Fields.Format = format;

        var match = await _harness.MatchAsync();

        TextOf(await ViewAsync(match.Captain, match), "capacity").ShouldBe(places.ToString());
    }

    [Theory]
    [InlineData(210, 30)]    // both ends of the rule are the same moment
    [InlineData(211, 31)]    // 3 hours before the start
    [InlineData(60, 30)]     // 30 minutes after the creation
    public async Task The_gathering_deadline_should_be_the_later_of_the_two(int minutesToStart, int minutesToDeadline)
    {
        var match = await _harness.MatchAsync(start: _harness.Now.AddMinutes(minutesToStart));

        (await ViewAsync(match.Captain, match)).GetProperty("gathering").GetProperty("deadline").GetDateTimeOffset()
            .ShouldBe(_harness.Now.AddMinutes(minutesToDeadline));
    }

    [Fact]
    public async Task A_match_made_in_the_last_second_of_the_hold_should_still_have_its_deadline_before_the_start()
    {
        var captain = await _harness.PlayerAsync();
        var start = _harness.Now.AddMinutes(60);
        var booking = await _harness.HoldAsync(captain, start);
        _harness.Clock.Advance(TimeSpan.FromSeconds(599));

        var match = await JsonOf(await PostMatchAsync(captain, booking));

        match.GetProperty("gathering").GetProperty("deadline").GetDateTimeOffset().ShouldBe(_harness.Now.AddMinutes(30));
        match.GetProperty("gathering").GetProperty("deadline").GetDateTimeOffset().ShouldBeLessThan(start);
    }

    [Fact]
    public async Task A_later_change_of_the_settings_should_not_touch_the_match()
    {
        var match = await _harness.MatchAsync();
        var before = await ViewAsync(match.Captain, match);

        await _harness.ExecuteAsync("""
            INSERT INTO settings.versions (version, free_cancellation_hours, active_match_limit, hold_minutes, min_lead_minutes,
                entry_opens_minutes, second_captain_hours, no_result_hours, auto_block_no_shows, changed_at, changed_by)
            SELECT max(version) + 1, 48, 2, 10, 60, 60, 24, 72, 3, now(), gen_random_uuid() FROM settings.versions
            """);
        try
        {
            var after = await ViewAsync(match.Captain, match);
            var next = await ViewAsync(match.Captain, await _harness.MatchAsync(match.Captain, match.Start.AddDays(1)));

            TextOf(after, "freeLeaveUntil").ShouldBe(TextOf(before, "freeLeaveUntil"));
            TextOf(after, "entryOpensAt").ShouldBe(TextOf(before, "entryOpensAt"));
            next.GetProperty("freeLeaveUntil").GetDateTimeOffset().ShouldBe(match.Start.AddDays(-1));
        }
        finally
        {
            await _harness.ExecuteAsync("""
                INSERT INTO settings.versions (version, free_cancellation_hours, active_match_limit, hold_minutes, min_lead_minutes,
                    entry_opens_minutes, second_captain_hours, no_result_hours, auto_block_no_shows, changed_at, changed_by)
                SELECT max(version) + 1, 24, 2, 10, 60, 30, 24, 72, 3, now(), gen_random_uuid() FROM settings.versions
                """);
        }
    }

    [Fact]
    public async Task A_repeat_should_answer_with_the_same_match_and_other_data_should_conflict()
    {
        var captain = await _harness.PlayerAsync();
        var booking = await _harness.HoldAsync(captain, _harness.Now.AddDays(2));
        var requestId = Guid.NewGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostMatchAsync(captain, booking, requestId: requestId)));
        _harness.Clock.Advance(TimeSpan.FromMinutes(20));   // the hold is long over
        var late = await PostMatchAsync(captain, booking, requestId: requestId);

        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(5);
        late.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = new HashSet<string>();
        foreach (var answer in answers.Append(late))
        {
            ids.Add(TextOf(await JsonOf(answer), "id"));
        }

        ids.Count.ShouldBe(1);
        await ShouldFailAsync(await PostMatchAsync(captain, booking, "Closed", requestId: requestId), HttpStatusCode.Conflict, "Matches.RequestIdReused");
        await ShouldFailAsync(await PostMatchAsync(captain, booking), HttpStatusCode.Conflict, "Matches.AlreadyCreated");
    }

    [Theory]
    [InlineData("Everyone", null, null, null, "Access")]
    [InlineData("1", null, null, null, "Access")]
    [InlineData("Open", 1200, null, null, "RatingMax")]
    [InlineData("Open", null, 1500, null, "RatingMax")]
    [InlineData("Open", 1500, 1200, null, "RatingMax")]
    [InlineData("Open", -1, 1200, null, "RatingMin")]
    [InlineData("Open", 1200, 5001, null, "RatingMax")]
    [InlineData("Open", null, null, "Keeper", "NeededPosition")]
    [InlineData("Closed", 1200, 1500, null, "RatingMin")]
    [InlineData("Closed", null, null, "Forward", "NeededPosition")]
    public async Task Bad_conditions_should_be_refused(string access, int? min, int? max, string? position, string property) =>
        await ShouldFailAsync(
            await PostMatchAsync(await _harness.PlayerAsync(), Guid.NewGuid(), access, min, max, position),
            HttpStatusCode.BadRequest, $"Validation.{property}");

    [Fact]
    public async Task Only_a_player_with_a_profile_and_an_own_hold_should_create_a_match()
    {
        var owner = await _harness.PlayerAsync();
        var other = await _harness.PlayerAsync();
        var stranger = _harness.WithoutProfile();
        var booking = await _harness.HoldAsync(owner, _harness.Now.AddDays(2));
        var own = await _harness.HoldAsync(stranger, _harness.Now.AddDays(2));

        await ShouldFailAsync(await PostMatchAsync(other, booking), HttpStatusCode.NotFound, "Matches.HoldNotFound");
        await ShouldFailAsync(await PostMatchAsync(other, Guid.NewGuid()), HttpStatusCode.NotFound, "Matches.HoldNotFound");
        await ShouldFailAsync(await PostMatchAsync(stranger, own), HttpStatusCode.NotFound, "Matches.ProfileNotFound");
        (await _harness.Api.ClientFor(null).GetAsync($"{MatchesUrl}/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_closed_match_should_be_hidden_from_others_and_an_open_one_not()
    {
        var other = await _harness.PlayerAsync();
        var closed = await _harness.MatchAsync(access: "Closed");
        var open = await _harness.MatchAsync();

        await ShouldFailAsync(await other.Http.GetAsync($"{MatchesUrl}/{closed.Id}"), HttpStatusCode.NotFound, "Matches.MatchNotFound");
        await ShouldFailAsync(await other.Http.GetAsync($"{MatchesUrl}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "Matches.MatchNotFound");
        var me = (await ViewAsync(other, open)).GetProperty("me");
        (TextOf(me, "membership"), TextOf(me, "canCancel"), me.GetProperty("requestCount").ValueKind).ShouldBe(("None", "False", JsonValueKind.Null));
    }

    // ---- the hold: its end, its release, its race with the match ----

    [Fact]
    public async Task The_hold_should_be_readable_until_it_is_released_and_the_slot_free_after_it()
    {
        var player = await _harness.PlayerAsync();
        var field = Guid.NewGuid();
        var start = _harness.Now.AddDays(2);
        var booking = await _harness.HoldAsync(player, start, field);
        var rival = await _harness.PlayerAsync();

        TextOf(await JsonOf(await player.Http.GetAsync($"{Holds}/current")), "bookingId").ShouldBe(booking.ToString());
        await ShouldFailAsync(await rival.Http.DeleteAsync($"{Holds}/{booking}"), HttpStatusCode.NotFound, "Bookings.HoldNotFound");
        await ShouldFailAsync(await _harness.PostHoldAsync(rival, field, start), HttpStatusCode.Conflict, "Bookings.SlotTaken");

        (await player.Http.DeleteAsync($"{Holds}/{booking}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await player.Http.DeleteAsync($"{Holds}/{booking}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await ShouldFailAsync(await player.Http.GetAsync($"{Holds}/current"), HttpStatusCode.NotFound, "Bookings.HoldNotFound");
        await ShouldFailAsync(await PostMatchAsync(player, booking), HttpStatusCode.Conflict, "Matches.HoldExpired");
        (await _harness.PostHoldAsync(rival, field, start)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_hold_with_a_match_should_not_be_released()
    {
        var match = await _harness.MatchAsync();

        await ShouldFailAsync(
            await match.Captain.Http.DeleteAsync($"{Holds}/{match.BookingId}"), HttpStatusCode.Conflict, "Bookings.HasMatch");
    }

    [Fact]
    public async Task An_expired_hold_should_not_come_back_with_a_match_before_the_timer_runs_or_after()
    {
        var captain = await _harness.PlayerAsync();
        var booking = await _harness.HoldAsync(captain, _harness.Now.AddDays(2));
        _harness.Clock.Advance(TimeSpan.FromMinutes(10));   // exactly holdExpiresAt

        await ShouldFailAsync(await PostMatchAsync(captain, booking), HttpStatusCode.Conflict, "Matches.HoldExpired");
        await _harness.HoldExpiredAsync(booking);
        await ShouldFailAsync(await PostMatchAsync(captain, booking), HttpStatusCode.Conflict, "Matches.HoldExpired");

        await _harness.WaitForBookingAsync(booking, "Expired");
    }

    [Fact]
    public async Task A_create_that_waited_for_the_lock_past_the_end_of_the_hold_should_be_refused()
    {
        var captain = await _harness.PlayerAsync();
        var field = Guid.NewGuid();
        var booking = await _harness.HoldAsync(captain, _harness.Now.AddDays(2), field);
        await using var connection = await _harness.Db.OpenConnectionAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand($"SELECT pg_advisory_xact_lock(hashtext('field:{field}'))", connection, holder))
        {
            await command.ExecuteNonQueryAsync();
        }

        var create = PostMatchAsync(captain, booking);
        (await Task.WhenAny(create, Task.Delay(500))).ShouldNotBe(create, "creating a match takes the lock of the field");
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));
        await holder.CommitAsync();

        await ShouldFailAsync(await create, HttpStatusCode.Conflict, "Matches.HoldExpired");
    }

    [Fact]
    public async Task Create_against_the_timer_and_a_rival_should_leave_one_owner_of_the_slot_in_15_rounds()
    {
        var created = 0;
        for (var round = 0; round < 15; round++)
        {
            var captain = await _harness.PlayerAsync();
            var rival = await _harness.PlayerAsync();
            var field = Guid.NewGuid();
            var start = _harness.Now.AddDays(2);
            var booking = await _harness.HoldAsync(captain, start, field);
            _harness.Clock.Advance(TimeSpan.FromSeconds(599));

            var create = PostMatchAsync(captain, booking);
            await Task.Delay(round);
            _harness.Clock.Advance(TimeSpan.FromSeconds(62));
            var timer = _harness.HoldExpiredAsync(booking);
            var steal = _harness.PostHoldAsync(rival, field, start);
            await timer;

            var outcome = await CodeOf(await create);
            if (outcome == "Created")
            {
                created++;
                (await CodeOf(await steal)).ShouldBe("Bookings.SlotTaken", $"round {round}");
                await _harness.WaitForBookingAsync(booking, "Confirmed");
            }
            else
            {
                outcome.ShouldBe("Matches.HoldExpired", $"round {round}");
                (await CodeOf(await steal)).ShouldBe("Created", $"round {round}");
                await _harness.WaitForBookingAsync(booking, "Expired");
            }
        }

        created.ShouldBeGreaterThan(0, "the race never went the way of the match");
    }

    [Fact]
    public async Task A_match_should_keep_its_slot_when_the_event_is_late()
    {
        var match = await _harness.MatchAsync();
        await BookingSql.SetStatusAsync(_harness.Db, match.BookingId, "Held");   // as if MatchCreatedV1 had not arrived
        _harness.Clock.Advance(TimeSpan.FromMinutes(12));

        await _harness.HoldExpiredAsync(match.BookingId);

        await _harness.WaitForBookingAsync(match.BookingId, "Held");
        await ShouldFailAsync(
            await _harness.PostHoldAsync(match.Captain, Guid.NewGuid(), match.Start.AddDays(1)), HttpStatusCode.Conflict, "Bookings.NotReady");
    }

    // ---- the gathering deadline and the end ----

    [Fact]
    public async Task A_match_that_is_not_full_should_be_cancelled_only_after_the_deadline_and_free_the_slot()
    {
        var match = await _harness.MatchAsync();

        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddSeconds(-1));
        await _harness.GatheringEndedAsync(match);
        TextOf(await ViewAsync(match.Captain, match), "status").ShouldBe("Active");

        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));
        await _harness.GatheringEndedAsync(match);
        await _harness.GatheringEndedAsync(match);

        var view = await ViewAsync(match.Captain, match);
        (TextOf(view, "status"), TextOf(view, "cancelReason"), TextOf(view, "takenSeats")).ShouldBe(("Cancelled", "NotGathered", "1"));
        await _harness.WaitForBookingAsync(match.BookingId, "Cancelled");
        (await _harness.ScalarAsync<string>($"SELECT cancel_reason FROM bookings.bookings WHERE id = '{match.BookingId}'")).ShouldBe("NotGathered");
        (await _harness.PostHoldAsync(await _harness.PlayerAsync(), match.FieldId, match.Start)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_very_late_gathering_timer_should_not_cancel_a_match_that_is_being_played()
    {
        var match = await _harness.MatchAsync();
        _harness.Clock.SetUtcNow(match.Start);

        await _harness.GatheringEndedAsync(match);

        TextOf(await ViewAsync(match.Captain, match), "status").ShouldBe("Active");
    }

    [Fact]
    public async Task The_end_of_the_booking_should_finish_the_match()
    {
        var match = await _harness.MatchAsync();
        await _harness.BookingEndedAsync(match);   // much too early
        await _harness.WaitForBookingAsync(match.BookingId, "Confirmed");
        _harness.Clock.SetUtcNow(match.Start.AddHours(1));

        TextOf(await ViewAsync(match.Captain, match), "status").ShouldBe("Finished");   // the timer is a minute late, the clock is not
        await _harness.BookingEndedAsync(match);

        await _harness.WaitForBookingAsync(match.BookingId, "Completed");
        for (var i = 0; i < 200 && await StoredStatusAsync(match) != "Finished"; i++)
        {
            await Task.Delay(25);
        }

        (await StoredStatusAsync(match)).ShouldBe("Finished");
    }

    [Fact]
    public async Task The_timers_should_be_stored_for_a_minute_after_the_deadline_and_the_end()
    {
        var match = await _harness.MatchAsync();

        (await TimerAsync("GatheringEnded", match.Id)).ShouldBe(match.Start.AddHours(-3).AddSeconds(60));
        (await TimerAsync("BookingEnded", match.BookingId)).ShouldBe(match.Start.AddHours(1).AddSeconds(60));
    }

    private Task<string> StoredStatusAsync(TestMatch match) =>
        _harness.ScalarAsync<string>($"SELECT status FROM matches.matches WHERE id = '{match.Id}'");

    private async Task<DateTimeOffset> TimerAsync(string message, Guid id) =>
        new(await _harness.ScalarAsync<DateTime>($"""
            SELECT execution_time FROM wolverine.wolverine_incoming_envelopes
            WHERE message_type LIKE '%{message}%' AND status = 'Scheduled' AND position(convert_to('{id}', 'UTF8') in body) > 0
            """));
}
