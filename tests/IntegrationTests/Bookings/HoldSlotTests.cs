using Bookings.Data;
using Bookings.Domain;
using Bookings.Features;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Bookings;

[Collection(PostgresCollection.Name)]
public sealed class HoldSlotTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly HoldSlotHarness _harness = new(postgres);

    private NpgsqlDataSource Db => postgres.DataSource;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    private static Guid NewId() => Guid.NewGuid();

    // ---- happy path ----

    [Fact]
    public async Task Hold_should_create_a_held_booking_with_values_copied_from_fields_and_settings()
    {
        var user = NewId();
        var field = NewId();
        var start = _harness.Start.ToOffset(TimeSpan.FromHours(4));   // the client speaks local time

        var result = await _harness.HoldAsync(user, NewId(), field, start);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Code : null);
        var response = result.Value;
        response.Status.ShouldBe("Held");
        response.PriceMinor.ShouldBe(6000);
        response.StartsAt.ShouldBe(start);
        response.EndsAt.ShouldBe(start.AddHours(1));
        response.HoldExpiresAt.ShouldBe(_harness.Now.AddMinutes(10));
        response.ServerTime.ShouldBe(_harness.Now);
        response.Replayed.ShouldBeFalse();

        var row = await ReadBookingAsync(response.BookingId);
        row.Status.ShouldBe("Held");
        row.HeldBy.ShouldBe(user);
        row.OwnerId.ShouldBe(_harness.Fields.OwnerId);
        row.Version.ShouldBe(1);
        row.PriceMinor.ShouldBe(6000);
        row.StartsAtUtc.ShouldBe(start.UtcDateTime);
        (await ScalarAsync("SELECT count(*) FROM bookings.requests WHERE user_id = @a AND status_code = 201", user)).ShouldBe(1);
    }

    // ---- idempotency ----

    [Fact]
    public async Task Retry_with_the_same_request_id_should_return_the_stored_answer_and_create_nothing()
    {
        var user = NewId();
        var field = NewId();
        var request = NewId();
        var first = (await _harness.HoldAsync(user, request, field, _harness.Start)).Value;

        _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        var retry = await _harness.HoldAsync(user, request, field, _harness.Start.AddMinutes(-1));

        retry.IsSuccess.ShouldBeTrue();
        retry.Value.BookingId.ShouldBe(first.BookingId);
        retry.Value.HoldExpiresAt.ShouldBe(first.HoldExpiresAt);
        retry.Value.Replayed.ShouldBeTrue();
        retry.Value.ServerTime.ShouldBe(_harness.Now);      // fresh clock, so the client countdown stays right
        _harness.Fields.Calls.ShouldBe(2);   // one hold: before the lock and under it
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a", field)).ShouldBe(1);
    }

    [Fact]
    public async Task Retry_should_match_the_same_instant_sent_with_another_offset()
    {
        var user = NewId();
        var field = NewId();
        var request = NewId();
        var first = (await _harness.HoldAsync(user, request, field, _harness.Start)).Value;

        var sameInstant = _harness.Start.ToOffset(TimeSpan.FromHours(4));
        var retry = await _harness.HoldAsync(user, request, field, sameInstant);

        retry.IsSuccess.ShouldBeTrue();
        retry.Value.BookingId.ShouldBe(first.BookingId);
    }

    [Fact]
    public async Task The_same_request_id_with_a_different_payload_should_conflict()
    {
        var user = NewId();
        var field = NewId();
        var request = NewId();
        await _harness.HoldAsync(user, request, field, _harness.Start);

        var other = await _harness.HoldAsync(user, request, field, _harness.Start, _harness.Start.AddHours(2));

        other.Error.ShouldBe(BookingErrors.RequestPayloadMismatch);
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a", field)).ShouldBe(1);
    }

    [Fact]
    public async Task The_same_request_id_from_another_user_is_a_different_request()
    {
        var request = NewId();
        var first = await _harness.HoldAsync(NewId(), request, NewId(), _harness.Start);

        var second = await _harness.HoldAsync(NewId(), request, NewId(), _harness.Start);

        second.IsSuccess.ShouldBeTrue();
        second.Value.Replayed.ShouldBeFalse();
        second.Value.BookingId.ShouldNotBe(first.Value.BookingId);
    }

    [Fact]
    public async Task Parallel_retries_with_the_same_request_id_should_create_one_booking_and_give_everyone_its_answer()
    {
        var user = NewId();
        var field = NewId();
        var request = NewId();

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => _harness.HoldAsync(user, request, field, _harness.Start))));

        results.ShouldAllBe(r => r.IsSuccess);
        results.Select(r => r.Value.BookingId).Distinct().Count().ShouldBe(1);
        results.Count(r => !r.Value.Replayed).ShouldBe(1);
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a", field)).ShouldBe(1);
        (await ScalarAsync("SELECT count(*) FROM bookings.requests WHERE user_id = @a", user)).ShouldBe(1);
    }

    [Fact]
    public async Task Retry_of_an_old_success_should_return_the_stored_answer_even_when_the_slot_is_now_closer_than_min_lead()
    {
        var user = NewId();
        var field = NewId();
        var request = NewId();
        var start = _harness.Now.AddHours(2);
        var first = (await _harness.HoldAsync(user, request, field, start)).Value;

        _harness.Clock.Advance(TimeSpan.FromMinutes(90));   // the slot is now 30 minutes away, min lead is 60

        var retry = await _harness.HoldAsync(user, request, field, start);

        retry.IsSuccess.ShouldBeTrue();
        retry.Value.BookingId.ShouldBe(first.BookingId);
        retry.Value.Replayed.ShouldBeTrue();
        _harness.Fields.Calls.ShouldBe(2);   // one hold: before the lock and under it
    }

    [Fact]
    public async Task A_new_request_for_a_slot_closer_than_min_lead_should_be_rejected_before_anything_else()
    {
        var user = NewId();
        var field = NewId();
        var start = _harness.Now.AddMinutes(59);

        var result = await _harness.HoldAsync(user, NewId(), field, start);

        result.Error.ShouldBe(BookingErrors.TooCloseToStart);
        _harness.Fields.Calls.ShouldBe(0);
        (await ScalarAsync("SELECT count(*) FROM bookings.requests WHERE user_id = @a", user)).ShouldBe(0);
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a", field)).ShouldBe(0);
    }

    [Fact]
    public async Task A_new_request_after_the_old_one_became_too_close_should_get_too_close_to_start()
    {
        var user = NewId();
        var field = NewId();
        var start = _harness.Now.AddHours(2);
        await _harness.HoldAsync(user, NewId(), field, start);
        _harness.Clock.Advance(TimeSpan.FromMinutes(90));

        var fresh = await _harness.HoldAsync(user, NewId(), field, start);

        fresh.Error.ShouldBe(BookingErrors.TooCloseToStart);
        _harness.Fields.Calls.ShouldBe(2);   // one hold: before the lock and under it
    }

    [Fact]
    public async Task A_start_exactly_min_lead_away_should_be_accepted()
    {
        var result = await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Now.AddMinutes(60));

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Failures_should_not_be_stored_so_a_retry_can_succeed_later()
    {
        var user = NewId();
        var request = NewId();
        var field = NewId();
        _harness.Fields.Status = SlotQuoteStatus.OutsideOpeningHours;
        (await _harness.HoldAsync(user, request, field, _harness.Start)).Error.ShouldBe(BookingErrors.OutsideOpeningHours);
        (await ScalarAsync("SELECT count(*) FROM bookings.requests WHERE user_id = @a", user)).ShouldBe(0);

        _harness.Fields.Status = SlotQuoteStatus.Available;
        var retry = await _harness.HoldAsync(user, request, field, _harness.Start);

        retry.IsSuccess.ShouldBeTrue();
        retry.Value.Replayed.ShouldBeFalse();
    }

    // ---- answers of Fields and validation ----

    [Theory]
    [InlineData(SlotQuoteStatus.FieldNotFound, "Bookings.FieldNotFound")]
    [InlineData(SlotQuoteStatus.OutsideOpeningHours, "Bookings.OutsideOpeningHours")]
    [InlineData(SlotQuoteStatus.InvalidPeriod, "Bookings.InvalidPeriod")]
    [InlineData(SlotQuoteStatus.TooFarAhead, "Bookings.TooFarAhead")]
    public async Task Fields_answers_should_become_domain_errors(SlotQuoteStatus status, string code)
    {
        _harness.Fields.Status = status;
        var field = NewId();

        var result = await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        result.Error.Code.ShouldBe(code);
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @a", field)).ShouldBe(0);
    }

    [Fact]
    public async Task A_period_that_does_not_end_after_it_starts_should_fail_validation_without_touching_fields()
    {
        var result = await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Start, _harness.Start);

        result.Error.Code.ShouldBe("Validation.EndsAt");
        _harness.Fields.Calls.ShouldBe(0);
    }

    // ---- races for the slot (more of them in step 3) ----

    [Fact]
    public async Task A_second_player_for_a_held_slot_should_get_slot_taken()
    {
        var field = NewId();
        await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        var second = await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        second.Error.ShouldBe(BookingErrors.SlotTaken);
    }

    [Fact]
    public async Task A_hold_should_wait_for_the_advisory_lock_of_its_own_player_but_not_of_other_players()
    {
        var user = NewId();
        await using var connection = await Db.OpenConnectionAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@user))", connection, holder))
        {
            lockCommand.Parameters.AddWithValue("user", user.ToString());   // same text the handler hashes
            await lockCommand.ExecuteNonQueryAsync();
        }

        var blocked = _harness.HoldAsync(user, NewId(), NewId(), _harness.Start);
        var finishedEarly = await Task.WhenAny(blocked, Task.Delay(TimeSpan.FromSeconds(1)));
        finishedEarly.ShouldNotBe(blocked, "the player's hold must wait for that player's lock");

        var otherPlayer = await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Start);
        otherPlayer.IsSuccess.ShouldBeTrue("another player's lock key must not be affected");

        await holder.CommitAsync();
        (await blocked).IsSuccess.ShouldBeTrue();
    }

    // ---- limits ----

    [Fact]
    public async Task A_player_with_a_hold_cannot_hold_another_slot()
    {
        var user = NewId();
        await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start);

        var second = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(5));

        second.Error.ShouldBe(BookingErrors.HoldAlreadyActive);
    }

    [Fact]
    public async Task A_player_can_hold_again_once_the_first_booking_is_confirmed()
    {
        var user = NewId();
        var first = (await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start)).Value;
        await BookingSql.SetStatusAsync(Db, first.BookingId, "Confirmed");

        var second = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(5));

        second.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Matches_should_count_towards_the_limit_and_the_time_wherever_the_player_joined_them()
    {
        var user = NewId();
        _harness.Matches.Add(user, NewId(), _harness.Start);

        var overlap = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddMinutes(30));
        var next = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(1));   // starts when the match ends
        await BookingSql.SetStatusAsync(Db, next.Value.BookingId, "Confirmed");
        _harness.Matches.Add(user, next.Value.BookingId, _harness.Start.AddHours(1));
        var third = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(10));

        overlap.Error.ShouldBe(BookingErrors.TimeOverlap);
        third.Error.ShouldBe(BookingErrors.TooManyActiveBookings);
    }

    [Fact]
    public async Task A_hold_whose_match_is_not_confirmed_yet_should_ask_to_retry()
    {
        var user = NewId();
        var first = (await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start)).Value;
        _harness.Matches.Add(user, first.BookingId, _harness.Start);

        var next = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(5));

        next.Error.ShouldBe(BookingErrors.NotReady);
    }

    [Fact]
    public async Task The_active_limit_should_come_from_the_settings()
    {
        var user = NewId();
        _harness.Settings.Current = _harness.Settings.Current with { ActiveMatchLimit = 1 };
        _harness.Matches.Add(user, NewId(), _harness.Start);

        var blocked = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(5));
        _harness.Settings.Current = _harness.Settings.Current with { ActiveMatchLimit = 3 };
        var allowed = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start.AddHours(5));

        blocked.Error.ShouldBe(BookingErrors.TooManyActiveBookings);
        allowed.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Lead_time_should_come_from_the_settings()
    {
        _harness.Settings.Current = _harness.Settings.Current with { MinLeadMinutes = 120 };

        var tooClose = await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Now.AddMinutes(119));
        var held = await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Start);

        tooClose.Error.ShouldBe(BookingErrors.TooCloseToStart);
        held.IsSuccess.ShouldBeTrue();
    }

    // ---- lazy expiry ----

    [Fact]
    public async Task An_expired_hold_of_the_same_field_should_step_aside_and_get_a_new_version()
    {
        var field = NewId();
        var old = (await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start)).Value;
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var next = await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        next.IsSuccess.ShouldBeTrue();
        var expired = await ReadBookingAsync(old.BookingId);
        expired.Status.ShouldBe("Expired");
        expired.Version.ShouldBe(2);
    }

    [Fact]
    public async Task An_expired_hold_of_the_same_player_on_another_field_should_not_block_a_new_hold()
    {
        var user = NewId();
        var old = (await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start)).Value;
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var next = await _harness.HoldAsync(user, NewId(), NewId(), _harness.Start);

        next.IsSuccess.ShouldBeTrue();
        (await ReadBookingAsync(old.BookingId)).Status.ShouldBe("Expired");
    }

    [Fact]
    public async Task A_hold_that_has_not_expired_should_not_be_touched()
    {
        var field = NewId();
        var old = (await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start)).Value;
        _harness.Clock.Advance(TimeSpan.FromMinutes(9));

        var next = await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        next.Error.ShouldBe(BookingErrors.SlotTaken);
        var row = await ReadBookingAsync(old.BookingId);
        row.Status.ShouldBe("Held");
        row.Version.ShouldBe(1);
    }

    [Fact]
    public async Task Expiry_should_roll_back_when_the_insert_then_fails()
    {
        var field = NewId();
        var start = _harness.Start;

        // An expired hold elsewhere on the field, and a confirmed booking on the slot we are going to ask for.
        var staleHold = BookingRow.Match(field, NewId(), startHour: 1) with { Period = Slot(start.AddHours(3), start.AddHours(4)) };
        var confirmed = BookingRow.Match(field, NewId(), startHour: 1) with { Status = "Confirmed", Period = Slot(start, start.AddHours(1)) };
        await BookingSql.InsertAsync(Db, staleHold);
        await BookingSql.InsertAsync(Db, confirmed);

        var result = await _harness.HoldAsync(NewId(), NewId(), field, start);

        result.Error.ShouldBe(BookingErrors.SlotTaken);
        var row = await ReadBookingAsync(staleHold.Id);
        row.Status.ShouldBe("Held");      // the timer will expire it; this request must not have half-applied it
        row.Version.ShouldBe(1);
    }

    [Fact]
    public async Task An_overdue_hold_with_a_match_should_keep_the_slot()
    {
        var field = NewId();
        var user = NewId();
        var held = (await _harness.HoldAsync(user, NewId(), field, _harness.Start)).Value;
        _harness.Matches.Add(user, held.BookingId, _harness.Start);   // created in time, MatchCreatedV1 is late
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var rival = await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start);

        rival.Error.ShouldBe(BookingErrors.SlotTaken);
        (await ReadBookingAsync(held.BookingId)).Status.ShouldBe("Held");
    }

    // ---- optimistic concurrency ----

    [Fact]
    public async Task Concurrent_updates_of_one_booking_should_be_detected_through_xmin()
    {
        var booking = (await _harness.HoldAsync(NewId(), NewId(), NewId(), _harness.Start)).Value;

        await using var scopeA = _harness.Services.CreateAsyncScope();
        await using var scopeB = _harness.Services.CreateAsyncScope();
        var a = scopeA.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var b = scopeB.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var rowA = await a.Bookings.SingleAsync(x => x.Id == booking.BookingId);
        var rowB = await b.Bookings.SingleAsync(x => x.Id == booking.BookingId);

        a.Entry(rowA).Property(x => x.UpdatedAt).CurrentValue = _harness.Now.AddMinutes(1);
        await a.SaveChangesAsync();
        b.Entry(rowB).Property(x => x.UpdatedAt).CurrentValue = _harness.Now.AddMinutes(2);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => b.SaveChangesAsync());
    }

    // ---- helpers ----

    private static string Slot(DateTimeOffset start, DateTimeOffset end) =>
        $"[{start.UtcDateTime:yyyy-MM-dd HH:mm}+00,{end.UtcDateTime:yyyy-MM-dd HH:mm}+00)";

    private async Task<long> ScalarAsync(string sql, Guid id)
    {
        await using var command = Db.CreateCommand(sql);
        command.Parameters.AddWithValue("a", id);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private sealed record BookingState(string Status, Guid HeldBy, Guid OwnerId, long Version, long PriceMinor, DateTime StartsAtUtc);

    private async Task<BookingState> ReadBookingAsync(Guid id)
    {
        await using var command = Db.CreateCommand("""
            SELECT status, held_by, owner_id, version, price_minor, lower(period)
            FROM bookings.bookings WHERE id = @a
            """);
        command.Parameters.AddWithValue("a", id);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).ShouldBeTrue();
        return new BookingState(
            reader.GetString(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetInt64(3), reader.GetInt64(4),
            DateTime.SpecifyKind(reader.GetDateTime(5), DateTimeKind.Utc));
    }
}
