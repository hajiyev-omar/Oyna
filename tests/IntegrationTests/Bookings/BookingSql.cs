using Npgsql;

namespace IntegrationTests.Bookings;

/// <summary>A bookings.bookings row for raw SQL. Period is text so that invalid shapes can be inserted on purpose.</summary>
internal sealed record BookingRow(
    Guid Id,
    Guid FieldId,
    Guid? HeldBy,
    string Kind,
    string Status,
    string? CancelReason,
    string Period,
    long PriceMinor,
    int CommissionBps,
    DateTimeOffset? HoldExpiresAt,
    DateTimeOffset? CollectionDeadline,
    DateTimeOffset? FreeCancelUntil,
    long? Version)
{
    private static readonly DateTimeOffset Day = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>[startHour, startHour + 1) on 2030-01-01 UTC, a valid Held match booking.</summary>
    public static BookingRow Match(Guid fieldId, Guid heldBy, int startHour) => new(
        Guid.NewGuid(), fieldId, heldBy, "Match", "Held", null,
        Slot(startHour, startHour + 1), 6000, 1000,
        HoldExpiresAt: Day.AddHours(startHour - 48),
        CollectionDeadline: Day.AddHours(startHour - 3),
        FreeCancelUntil: Day.AddHours(startHour - 24),
        Version: null);

    public static BookingRow OwnerBlock(Guid fieldId, int startHour) => new(
        Guid.NewGuid(), fieldId, null, "OwnerBlock", "Confirmed", null,
        Slot(startHour, startHour + 1), 0, 0, null, null, null, null);

    public static string Slot(int startHour, int endHour) =>
        $"[{Day.AddHours(startHour):yyyy-MM-dd HH:mm}+00,{Day.AddHours(endHour):yyyy-MM-dd HH:mm}+00)";
}

internal static class BookingSql
{
    public static async Task InsertAsync(NpgsqlDataSource dataSource, BookingRow row)
    {
        var version = row.Version is null ? "DEFAULT" : "@version";
        await using var command = dataSource.CreateCommand($"""
            INSERT INTO bookings.bookings
                (id, field_id, owner_id, kind, held_by, period, status, cancel_reason, price_minor, commission_bps,
                 hold_expires_at, collection_deadline, free_cancel_until, version, created_at, updated_at)
            VALUES
                (@id, @field, @owner, @kind, @heldBy, CAST(@period AS tstzrange), @status, @cancelReason, @price, @bps,
                 @holdExpires, @deadline, @freeCancel, {version}, now(), now())
            """);

        command.Parameters.AddWithValue("id", row.Id);
        command.Parameters.AddWithValue("field", row.FieldId);
        command.Parameters.AddWithValue("owner", Guid.NewGuid());
        command.Parameters.AddWithValue("kind", row.Kind);
        command.Parameters.AddWithValue("heldBy", (object?)row.HeldBy ?? DBNull.Value);
        command.Parameters.AddWithValue("period", row.Period);
        command.Parameters.AddWithValue("status", row.Status);
        command.Parameters.AddWithValue("cancelReason", (object?)row.CancelReason ?? DBNull.Value);
        command.Parameters.AddWithValue("price", row.PriceMinor);
        command.Parameters.AddWithValue("bps", row.CommissionBps);
        command.Parameters.AddWithValue("holdExpires", (object?)row.HoldExpiresAt ?? DBNull.Value);
        command.Parameters.AddWithValue("deadline", (object?)row.CollectionDeadline ?? DBNull.Value);
        command.Parameters.AddWithValue("freeCancel", (object?)row.FreeCancelUntil ?? DBNull.Value);
        if (row.Version is { } v)
        {
            command.Parameters.AddWithValue("version", v);
        }

        await command.ExecuteNonQueryAsync();
    }

    public static async Task SetStatusAsync(NpgsqlDataSource dataSource, Guid id, string status, string? cancelReason = null)
    {
        await using var command = dataSource.CreateCommand(
            "UPDATE bookings.bookings SET status = @status, cancel_reason = @reason WHERE id = @id");
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("reason", (object?)cancelReason ?? DBNull.Value);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<long> ScalarAsync(NpgsqlDataSource dataSource, string sql, Guid id)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
