using System.Text.RegularExpressions;
using Bookings.Contracts;
using Bookings.Domain;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Bookings;

/// <summary>
/// Step 4: SlotHeldV1, BookingExpiredV1 and the HoldExpired timer through Wolverine's EF Core outbox (rules 3 and 8).
/// Events are observed twice: as envelopes in the wolverine schema (what the transaction wrote) and as messages
/// delivered to <see cref="BookingEventsHandler"/> (what a consumer gets after the commit).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class HoldExpiryEventsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string HoldExpiredType = "%HoldExpired%";

    private readonly HoldSlotHarness _harness = new(postgres);

    private NpgsqlDataSource Db => postgres.DataSource;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    private static Guid NewId() => Guid.NewGuid();

    private async Task<HoldSlotResponse> HoldAsync(Guid? field = null, Guid? user = null)
    {
        var result = await _harness.HoldAsync(user ?? NewId(), NewId(), field ?? NewId(), _harness.Start);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Code : null);
        return new HoldSlotResponse(result.Value.BookingId, result.Value.HoldExpiresAt);
    }

    private sealed record HoldSlotResponse(Guid BookingId, DateTimeOffset HoldExpiresAt);

    // ---- SlotHeldV1 and the timer: written by the booking's own transaction ----

    [Fact]
    public async Task Hold_should_deliver_SlotHeldV1_with_the_booking_values_after_the_commit()
    {
        var field = NewId();
        var user = NewId();
        var start = _harness.Start;

        var hold = (await _harness.HoldAsync(user, NewId(), field, start)).Value;

        var delivered = await BookingEventsHandler.WaitForAsync<SlotHeldV1>(hold.BookingId);
        var e = delivered.ShouldHaveSingleItem();
        e.EventId.ShouldNotBe(Guid.Empty);
        e.OccurredAt.ShouldBe(_harness.Now);
        e.Version.ShouldBe(1);
        e.FieldId.ShouldBe(field);
        e.OwnerId.ShouldBe(_harness.Fields.OwnerId);
        e.HeldBy.ShouldBe(user);
        e.PeriodStart.ShouldBe(start);
        e.PeriodEnd.ShouldBe(start.AddHours(1));
        e.PriceMinor.ShouldBe(6000);
        e.HoldExpiresAt.ShouldBe(hold.HoldExpiresAt);
    }

    [Fact]
    public async Task SlotHeldV1_and_HoldExpired_should_be_written_by_the_booking_transaction_before_its_commit()
    {
        var field = NewId();

        // A deferred trigger runs inside the booking's transaction at COMMIT and records which envelopes of this
        // booking it can see. Uncommitted rows of other transactions are invisible to it, so a count of 1 proves the
        // outbox wrote the envelope in this very transaction. (xmin cannot prove it: EF Core saves inside a savepoint,
        // so the booking row carries a subtransaction id while the envelope carries the parent's.)
        await ExecuteAsync($"""
            CREATE TABLE bookings.test_seen (booking_id uuid, timers bigint, slot_held bigint);
            CREATE FUNCTION bookings.test_seen_at_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO bookings.test_seen SELECT NEW.id,
                    (SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                     WHERE message_type LIKE '{HoldExpiredType}' AND position(convert_to(NEW.id::text, 'UTF8') in body) > 0),
                    (SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                     WHERE message_type LIKE '%SlotHeldV1%' AND position(convert_to(NEW.id::text, 'UTF8') in body) > 0);
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER test_seen_at_commit AFTER INSERT ON bookings.bookings
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.field_id = '{field}')
                EXECUTE FUNCTION bookings.test_seen_at_commit();
            """);
        try
        {
            var hold = await HoldAsync(field: field);

            await using var command = Db.CreateCommand("SELECT timers, slot_held FROM bookings.test_seen WHERE booking_id = @id");
            command.Parameters.AddWithValue("id", hold.BookingId);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).ShouldBeTrue("the trigger did not run at commit");
            reader.GetInt64(0).ShouldBe(1, "HoldExpired seen inside the booking transaction");
            reader.GetInt64(1).ShouldBe(1, "SlotHeldV1 seen inside the booking transaction");
        }
        finally
        {
            await ExecuteAsync("""
                DROP TRIGGER test_seen_at_commit ON bookings.bookings;
                DROP FUNCTION bookings.test_seen_at_commit();
                DROP TABLE bookings.test_seen;
                """);
        }
    }

    [Fact]
    public async Task The_HoldExpired_record_should_exist_scheduled_for_hold_expires_at_plus_60_seconds()
    {
        var hold = await HoldAsync();

        var timer = (await TimerEnvelopesAsync(hold.BookingId)).ShouldHaveSingleItem();

        timer.Status.ShouldBe("Scheduled");
        timer.ExecutionTime.ShouldBe(hold.HoldExpiresAt + TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task The_timer_delay_in_code_should_match_the_timer_table_of_the_core_document()
    {
        var document = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "docs", "core-booking.md"));

        var row = TimerRow().Match(document);

        row.Success.ShouldBeTrue("the row `HoldExpired` | Bookings | ... | T3 is missing from the timer table");
        row.Groups["delay"].Value.ShouldBe("hold_expires_at + 60 с");
        Booking.TimerDelay.ShouldBe(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task A_failed_commit_should_leave_no_booking_no_SlotHeldV1_and_no_timer()
    {
        var field = NewId();
        var timersBefore = await CountAsync("SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE message_type LIKE @type", HoldExpiredType);

        // A deferred constraint trigger fails at COMMIT, after the booking, the event and the timer are all written.
        await ExecuteAsync($"""
            CREATE FUNCTION bookings.test_fail_commit() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'test: commit refused'; END $$;
            CREATE CONSTRAINT TRIGGER test_fail_commit AFTER INSERT ON bookings.bookings
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.field_id = '{field}')
                EXECUTE FUNCTION bookings.test_fail_commit();
            """);
        try
        {
            await Should.ThrowAsync<Exception>(() => _harness.HoldAsync(NewId(), NewId(), field, _harness.Start));
        }
        finally
        {
            await ExecuteAsync("DROP TRIGGER test_fail_commit ON bookings.bookings; DROP FUNCTION bookings.test_fail_commit();");
        }

        (await CountAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @type::uuid", field.ToString())).ShouldBe(0);
        (await CountAsync("SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE message_type LIKE @type", HoldExpiredType))
            .ShouldBe(timersBefore);
        (await CountAsync(
            "SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE position(convert_to(@type, 'UTF8') in body) > 0",
            field.ToString())).ShouldBe(0);
        await Task.Delay(1000);
        BookingEventsHandler.ForField(field).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_replay_with_the_same_request_id_should_publish_nothing_new()
    {
        var user = NewId();
        var request = NewId();
        var field = NewId();
        var first = (await _harness.HoldAsync(user, request, field, _harness.Start)).Value;
        await BookingEventsHandler.WaitForAsync<SlotHeldV1>(first.BookingId);

        var replay = await _harness.HoldAsync(user, request, field, _harness.Start);

        replay.Value.Replayed.ShouldBeTrue();
        await Task.Delay(1000);
        BookingEventsHandler.For(first.BookingId).OfType<SlotHeldV1>().Count().ShouldBe(1);
        (await TimerEnvelopesAsync(first.BookingId)).Count.ShouldBe(1);
    }

    // ---- lazy expiry in HoldSlot ----

    [Fact]
    public async Task Lazy_expiry_should_publish_BookingExpiredV1_for_every_expired_hold_with_the_version_after_expiry()
    {
        var field = NewId();
        var user = NewId();
        var onField = await HoldAsync(field: field);           // blocks the slot on this field
        var ofPlayer = await HoldAsync(user: user);            // blocks this player's limit, on another field
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var next = await _harness.HoldAsync(user, NewId(), field, _harness.Start);

        next.IsSuccess.ShouldBeTrue(next.IsFailure ? next.Error.Code : null);
        foreach (var id in new[] { onField.BookingId, ofPlayer.BookingId })
        {
            var e = (await BookingEventsHandler.WaitForAsync<BookingExpiredV1>(id)).ShouldHaveSingleItem();
            e.Version.ShouldBe(2);
            e.OccurredAt.ShouldBe(_harness.Now);
            (await ScalarAsync<long>("SELECT version FROM bookings.bookings WHERE id = @id", id)).ShouldBe(e.Version);
        }
    }

    [Fact]
    public async Task Lazy_expiry_should_roll_back_with_its_events_when_the_insert_then_fails()
    {
        var field = NewId();
        var start = _harness.Start;
        var staleHold = BookingRow.Match(field, NewId(), startHour: 1) with { Period = Slot(start.AddHours(3), start.AddHours(4)) };
        var confirmed = BookingRow.Match(field, NewId(), startHour: 1) with { Status = "Confirmed", Period = Slot(start, start.AddHours(1)) };
        await BookingSql.InsertAsync(Db, staleHold);
        await BookingSql.InsertAsync(Db, confirmed);

        var result = await _harness.HoldAsync(NewId(), NewId(), field, start);

        result.Error.ShouldBe(BookingErrors.SlotTaken);
        (await ScalarAsync<string>("SELECT status FROM bookings.bookings WHERE id = @id", staleHold.Id)).ShouldBe("Held");
        (await CountAsync(
            "SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE position(convert_to(@type, 'UTF8') in body) > 0",
            staleHold.Id.ToString())).ShouldBe(0);
        await Task.Delay(1000);
        BookingEventsHandler.For(staleHold.Id).ShouldBeEmpty();
    }

    [Fact]
    public async Task Lazy_expiry_should_write_BookingExpiredV1_in_the_HoldSlot_transaction_before_its_commit()
    {
        var field = NewId();
        var hold = await HoldAsync(field: field);
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var seen = await ExpiredEnvelopesSeenAtCommitAsync(hold.BookingId,
            async () => (await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start)).IsSuccess.ShouldBeTrue());

        seen.ShouldBe(1);
    }

    // ---- the HoldExpired timer ----

    [Fact]
    public async Task The_timer_should_expire_an_overdue_hold_once_and_a_second_run_should_do_nothing()
    {
        var hold = await HoldAsync();
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        await _harness.FireHoldExpiredAsync(hold.BookingId);
        await _harness.FireHoldExpiredAsync(hold.BookingId);

        (await ScalarAsync<string>("SELECT status FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe("Expired");
        (await ScalarAsync<long>("SELECT version FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe(2);
        var e = (await BookingEventsHandler.WaitForAsync<BookingExpiredV1>(hold.BookingId)).ShouldHaveSingleItem();
        e.Version.ShouldBe(2);
        await Task.Delay(1000);
        BookingEventsHandler.For(hold.BookingId).OfType<BookingExpiredV1>().Count().ShouldBe(1);
    }

    [Fact]
    public async Task The_timer_should_write_BookingExpiredV1_in_its_own_transaction_before_its_commit()
    {
        var hold = await HoldAsync();
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        var seen = await ExpiredEnvelopesSeenAtCommitAsync(hold.BookingId, () => _harness.FireHoldExpiredAsync(hold.BookingId));

        seen.ShouldBe(1);
    }

    [Fact]
    public async Task The_timer_should_do_nothing_before_hold_expires_at()
    {
        var hold = await HoldAsync();
        _harness.Clock.Advance(TimeSpan.FromMinutes(9));

        await _harness.FireHoldExpiredAsync(hold.BookingId);

        (await ScalarAsync<string>("SELECT status FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe("Held");
        (await ScalarAsync<long>("SELECT version FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe(1);
        await Task.Delay(1000);
        BookingEventsHandler.For(hold.BookingId).OfType<BookingExpiredV1>().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_timer_should_not_touch_a_booking_that_is_already_confirmed()
    {
        var hold = await HoldAsync();
        await BookingSql.SetStatusAsync(Db, hold.BookingId, "Confirmed");
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        await _harness.FireHoldExpiredAsync(hold.BookingId);

        (await ScalarAsync<string>("SELECT status FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe("Confirmed");
        await Task.Delay(1000);
        BookingEventsHandler.For(hold.BookingId).OfType<BookingExpiredV1>().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_timer_should_not_touch_an_overdue_hold_that_has_a_match()
    {
        var hold = await HoldAsync();
        _harness.Matches.Add(NewId(), hold.BookingId, _harness.Start);
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));

        await _harness.FireHoldExpiredAsync(hold.BookingId);

        (await ScalarAsync<string>("SELECT status FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe("Held");
    }

    [Fact]
    public async Task The_timer_after_lazy_expiry_should_add_no_second_BookingExpiredV1()
    {
        var field = NewId();
        var hold = await HoldAsync(field: field);
        _harness.Clock.Advance(TimeSpan.FromMinutes(11));
        (await _harness.HoldAsync(NewId(), NewId(), field, _harness.Start)).IsSuccess.ShouldBeTrue();
        await BookingEventsHandler.WaitForAsync<BookingExpiredV1>(hold.BookingId);

        await _harness.FireHoldExpiredAsync(hold.BookingId);

        await Task.Delay(1000);
        BookingEventsHandler.For(hold.BookingId).OfType<BookingExpiredV1>().Count().ShouldBe(1);
        (await ScalarAsync<long>("SELECT version FROM bookings.bookings WHERE id = @id", hold.BookingId)).ShouldBe(2);
    }

    [Fact]
    public async Task Timer_and_lazy_expiry_racing_for_one_hold_should_expire_it_exactly_once_in_30_rounds()
    {
        var problems = new List<string>();
        for (var round = 0; round < 30; round++)
        {
            var field = NewId();
            var hold = await HoldAsync(field: field);
            _harness.Clock.Advance(TimeSpan.FromMinutes(11));

            var timer = Task.Run(() => _harness.FireHoldExpiredAsync(hold.BookingId));
            var rival = Task.Run(() => _harness.HoldAsync(NewId(), NewId(), field, _harness.Start));
            await timer;
            var rivalResult = await rival;

            if (rivalResult.IsFailure)
            {
                problems.Add($"round {round}: rival got {rivalResult.Error.Code}");
            }

            await BookingEventsHandler.WaitForAsync<BookingExpiredV1>(hold.BookingId, count: 2, seconds: 1);
            var events = BookingEventsHandler.For(hold.BookingId).OfType<BookingExpiredV1>().Count();
            var version = await ScalarAsync<long>("SELECT version FROM bookings.bookings WHERE id = @id", hold.BookingId);
            if (events != 1 || version != 2)
            {
                problems.Add($"round {round}: {events} events, version {version}");
            }
        }

        problems.ShouldBeEmpty();
    }

    // ---- helpers ----

    /// <summary>The body is Wolverine's binary envelope with the message JSON inside, so the id is searched as bytes.</summary>
    private sealed record TimerEnvelope(string Status, DateTimeOffset ExecutionTime);

    private async Task<List<TimerEnvelope>> TimerEnvelopesAsync(Guid bookingId)
    {
        await using var command = Db.CreateCommand("""
            SELECT status, execution_time FROM wolverine.wolverine_incoming_envelopes
            WHERE message_type LIKE @type AND position(convert_to(@id, 'UTF8') in body) > 0
            """);
        command.Parameters.AddWithValue("type", HoldExpiredType);
        command.Parameters.AddWithValue("id", bookingId.ToString());
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<TimerEnvelope>();
        while (await reader.ReadAsync())
        {
            rows.Add(new TimerEnvelope(reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1)));
        }

        return rows;
    }

    /// <summary>
    /// Runs <paramref name="act"/> with a deferred trigger on the Held → Expired update of one booking. At COMMIT,
    /// inside the expiring transaction, the trigger counts the BookingExpiredV1 envelopes of that booking it can see.
    /// Other transactions' uncommitted rows are invisible to it, so 1 means: stored by this transaction, before commit.
    /// Delivery alone does not prove it: a message the outbox never stored can still reach a local handler.
    /// </summary>
    private async Task<long> ExpiredEnvelopesSeenAtCommitAsync(Guid bookingId, Func<Task> act)
    {
        await ExecuteAsync($"""
            CREATE TABLE bookings.test_expired_seen (booking_id uuid, events bigint);
            CREATE FUNCTION bookings.test_expired_seen_at_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO bookings.test_expired_seen SELECT NEW.id,
                    (SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                     WHERE message_type LIKE '%BookingExpiredV1%' AND position(convert_to(NEW.id::text, 'UTF8') in body) > 0);
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER test_expired_seen_at_commit AFTER UPDATE ON bookings.bookings
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.id = '{bookingId}' AND NEW.status = 'Expired')
                EXECUTE FUNCTION bookings.test_expired_seen_at_commit();
            """);
        try
        {
            await act();
            await using var command = Db.CreateCommand("SELECT events FROM bookings.test_expired_seen WHERE booking_id = @id");
            command.Parameters.AddWithValue("id", bookingId);
            var seen = await command.ExecuteScalarAsync();
            seen.ShouldNotBeNull("the booking was not expired, so the trigger never ran");
            return (long)seen;
        }
        finally
        {
            await ExecuteAsync("""
                DROP TRIGGER test_expired_seen_at_commit ON bookings.bookings;
                DROP FUNCTION bookings.test_expired_seen_at_commit();
                DROP TABLE bookings.test_expired_seen;
                """);
        }
    }

    private async Task<T> ScalarAsync<T>(string sql, Guid id)
    {
        await using var command = Db.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountAsync(string sql, string type)
    {
        await using var command = Db.CreateCommand(sql);
        command.Parameters.AddWithValue("type", type);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = Db.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    private static string Slot(DateTimeOffset start, DateTimeOffset end) =>
        $"[{start.UtcDateTime:yyyy-MM-dd HH:mm}+00,{end.UtcDateTime:yyyy-MM-dd HH:mm}+00)";

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Oyna.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Oyna.slnx not found.");
    }

    [GeneratedRegex(@"^\| `HoldExpired` \| Bookings \| `(?<delay>[^`]+)` \| T3 \|", RegexOptions.Multiline)]
    private static partial Regex TimerRow();
}
