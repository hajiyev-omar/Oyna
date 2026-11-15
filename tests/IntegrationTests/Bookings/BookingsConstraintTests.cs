using Npgsql;

namespace IntegrationTests.Bookings;

/// <summary>
/// The database, not the code, is the last line of defence (golden rule 7). Rows are inserted with raw SQL
/// so that each test hits exactly one constraint, and the constraint name is asserted, not just "some error".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BookingsConstraintTests(PostgresFixture postgres)
{
    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";
    private const string ExclusionViolation = "23P01";

    private NpgsqlDataSource Db => postgres.DataSource;

    // ---- ex_bookings_no_overlap ----

    [Fact]
    public async Task Overlapping_slots_on_one_field_are_rejected()
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10));

        var overlapping = BookingRow.Match(field, Guid.NewGuid(), startHour: 10) with { Period = BookingRow.Slot(10, 12) };

        await AssertViolation(ExclusionViolation, "ex_bookings_no_overlap", () => BookingSql.InsertAsync(Db, overlapping));
    }

    [Fact]
    public async Task Partially_overlapping_slot_is_rejected()
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10) with { Period = BookingRow.Slot(10, 12) });

        var other = BookingRow.Match(field, Guid.NewGuid(), startHour: 11) with { Period = BookingRow.Slot(11, 13) };

        await AssertViolation(ExclusionViolation, "ex_bookings_no_overlap", () => BookingSql.InsertAsync(Db, other));
    }

    [Fact]
    public async Task Back_to_back_slots_are_allowed_because_the_range_is_half_open()
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10));

        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 11));
    }

    [Fact]
    public async Task The_same_time_on_another_field_is_allowed()
    {
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10));

        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10));
    }

    [Theory]
    [InlineData("Collecting")]
    [InlineData("Confirmed")]
    [InlineData("Completed")]
    public async Task Every_active_status_blocks_the_slot(string status)
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10) with { Status = status });

        await AssertViolation(ExclusionViolation, "ex_bookings_no_overlap",
            () => BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10)));
    }

    [Theory]
    [InlineData("Expired", null)]
    [InlineData("Cancelled", "ByCaptain")]
    public async Task Expired_and_cancelled_bookings_do_not_block_the_slot(string status, string? reason)
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10) with { Status = status, CancelReason = reason });

        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10));
    }

    [Fact]
    public async Task A_slot_is_released_when_the_hold_becomes_expired()
    {
        var field = Guid.NewGuid();
        var first = BookingRow.Match(field, Guid.NewGuid(), startHour: 10);
        await BookingSql.InsertAsync(Db, first);
        await AssertViolation(ExclusionViolation, "ex_bookings_no_overlap",
            () => BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10)));

        await BookingSql.SetStatusAsync(Db, first.Id, "Expired");

        await BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10));
    }

    [Fact]
    public async Task An_owner_block_and_a_match_cannot_overlap()
    {
        var field = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.OwnerBlock(field, startHour: 10));

        await AssertViolation(ExclusionViolation, "ex_bookings_no_overlap",
            () => BookingSql.InsertAsync(Db, BookingRow.Match(field, Guid.NewGuid(), startHour: 10)));
    }

    // ---- ux_bookings_one_hold_per_player / limit index ----

    [Fact]
    public async Task A_player_cannot_have_two_held_bookings()
    {
        var player = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 10));

        await AssertViolation(UniqueViolation, "ux_bookings_one_hold_per_player",
            () => BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 14)));
    }

    [Fact]
    public async Task Different_players_can_hold_different_slots()
    {
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10));

        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10));
    }

    [Fact]
    public async Task A_second_hold_is_allowed_once_the_first_one_is_paid()
    {
        var player = Guid.NewGuid();
        var first = BookingRow.Match(Guid.NewGuid(), player, startHour: 10);
        await BookingSql.InsertAsync(Db, first);

        await BookingSql.SetStatusAsync(Db, first.Id, "Collecting");

        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 14));
    }

    [Fact]
    public async Task Several_collecting_bookings_per_player_are_not_blocked_by_an_index_the_limit_is_counted_in_code()
    {
        // max_collecting_per_captain = 2 is enforced by HoldSlot under an advisory lock. The supporting index must
        // therefore be non-unique, or a legitimate second Collecting booking would fail here.
        var player = Guid.NewGuid();
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 10) with { Status = "Collecting" });
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 12) with { Status = "Collecting" });
        await BookingSql.InsertAsync(Db, BookingRow.Match(Guid.NewGuid(), player, startHour: 14) with { Status = "Collecting" });
    }

    // ---- CHECK constraints ----

    [Theory]
    [InlineData("[2030-01-01 10:00+00,2030-01-01 11:00+00]", "ck_period_shape")]   // upper bound inclusive
    [InlineData("(2030-01-01 10:00+00,2030-01-01 11:00+00)", "ck_period_shape")]   // lower bound exclusive
    [InlineData("empty", "ck_period_shape")]
    public async Task Period_must_be_a_non_empty_half_open_range(string period, string constraint)
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Period = period };

        await AssertViolation(CheckViolation, constraint, () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task Collection_deadline_must_be_before_the_start()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10);
        var atStart = row with { CollectionDeadline = new DateTimeOffset(2030, 1, 1, 10, 0, 0, TimeSpan.Zero) };

        await AssertViolation(CheckViolation, "ck_deadline_before_start", () => BookingSql.InsertAsync(Db, atStart));
    }

    [Fact]
    public async Task A_match_needs_all_four_timing_fields()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { FreeCancelUntil = null };

        await AssertViolation(CheckViolation, "ck_match_fields", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task An_owner_block_needs_no_timing_fields()
    {
        await BookingSql.InsertAsync(Db, BookingRow.OwnerBlock(Guid.NewGuid(), startHour: 10));
    }

    [Fact]
    public async Task Cancelled_requires_a_reason()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Status = "Cancelled", CancelReason = null };

        await AssertViolation(CheckViolation, "ck_cancel_reason", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task A_reason_is_only_allowed_when_cancelled()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { CancelReason = "ByOwner" };

        await AssertViolation(CheckViolation, "ck_cancel_reason", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task Unknown_cancel_reason_is_rejected()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Status = "Cancelled", CancelReason = "Whatever" };

        await AssertViolation(CheckViolation, "ck_cancel_reason_value", () => BookingSql.InsertAsync(Db, row));
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("held")]
    public async Task Unknown_status_is_rejected(string status)
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Status = status };

        await AssertViolation(CheckViolation, "ck_status", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task Unknown_kind_is_rejected()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Kind = "Tournament" };

        await AssertViolation(CheckViolation, "ck_kind", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task Price_cannot_be_negative()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { PriceMinor = -1 };

        await AssertViolation(CheckViolation, "ck_price", () => BookingSql.InsertAsync(Db, row));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10001)]
    public async Task Commission_must_be_within_0_and_10000_bps(int bps)
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { CommissionBps = bps };

        await AssertViolation(CheckViolation, "ck_commission", () => BookingSql.InsertAsync(Db, row));
    }

    [Fact]
    public async Task Version_starts_at_one_by_default_and_cannot_be_zero()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10);
        await BookingSql.InsertAsync(Db, row);
        Assert.Equal(1, await BookingSql.ScalarAsync(Db, "SELECT version FROM bookings.bookings WHERE id = @id", row.Id));

        var zero = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 12) with { Version = 0 };
        await AssertViolation(CheckViolation, "ck_version", () => BookingSql.InsertAsync(Db, zero));
    }

    [Fact]
    public async Task Version_holds_values_beyond_int32()
    {
        var row = BookingRow.Match(Guid.NewGuid(), Guid.NewGuid(), startHour: 10) with { Version = 5_000_000_000 };
        await BookingSql.InsertAsync(Db, row);

        Assert.Equal(5_000_000_000, await BookingSql.ScalarAsync(Db, "SELECT version FROM bookings.bookings WHERE id = @id", row.Id));
    }

    // ---- bookings.requests ----

    [Fact]
    public async Task The_same_request_id_cannot_be_stored_twice_for_a_user()
    {
        var user = Guid.NewGuid();
        var request = Guid.NewGuid();
        await InsertRequestAsync(user, request);

        await AssertViolation(UniqueViolation, "pk_requests", () => InsertRequestAsync(user, request));
    }

    [Fact]
    public async Task The_same_request_id_is_allowed_for_different_users()
    {
        var request = Guid.NewGuid();
        await InsertRequestAsync(Guid.NewGuid(), request);

        await InsertRequestAsync(Guid.NewGuid(), request);
    }

    private async Task InsertRequestAsync(Guid user, Guid request)
    {
        await using var command = Db.CreateCommand("""
            INSERT INTO bookings.requests (user_id, request_id, payload_hash, status_code, response, created_at)
            VALUES (@user, @request, @hash, 201, '{}'::jsonb, now())
            """);
        command.Parameters.AddWithValue("user", user);
        command.Parameters.AddWithValue("request", request);
        command.Parameters.AddWithValue("hash", new byte[] { 1, 2, 3 });
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AssertViolation(string sqlState, string constraint, Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(action);

        Assert.Equal(sqlState, exception.SqlState);
        Assert.Equal(constraint, exception.ConstraintName);
    }
}
