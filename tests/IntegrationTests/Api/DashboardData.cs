namespace IntegrationTests.Api;

internal static class DashboardData
{
    public static DateTimeOffset Baku(string local) =>
        new DateTimeOffset(DateTime.Parse(local, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromHours(4)).ToUniversalTime();

    /// <param name="start">In Baku, for half an hour, on a field of its own.</param>
    /// <param name="status">A status of a match, or OwnerBlock.</param>
    public static async Task BookAsync(
        this PostgresFixture postgres, string start, string status, string made = "2040-01-01 00:00", long price = 1000)
    {
        await using var command = postgres.DataSource.CreateCommand("""
            INSERT INTO bookings.bookings
                (id, field_id, owner_id, kind, held_by, period, status, cancel_reason, price_minor, hold_expires_at, created_at, updated_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(),
                CASE @status WHEN 'OwnerBlock' THEN 'OwnerBlock' ELSE 'Match' END,
                CASE @status WHEN 'OwnerBlock' THEN NULL ELSE gen_random_uuid() END,
                tstzrange(@start, @start + interval '30 minutes'),
                CASE @status WHEN 'OwnerBlock' THEN 'Confirmed' ELSE @status END,
                CASE @status WHEN 'Cancelled' THEN 'ByCaptain' END, @price,
                CASE @status WHEN 'OwnerBlock' THEN NULL ELSE @made END, @made, @made)
            """);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("start", Baku(start));
        command.Parameters.AddWithValue("made", Baku(made));
        command.Parameters.AddWithValue("price", price);
        await command.ExecuteNonQueryAsync();
    }
}
