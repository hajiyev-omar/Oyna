using Bookings.Contracts;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// T3 <c>Held → Expired</c>, the one place that decides it. Used by the <c>HoldExpired</c> timer (one booking) and by
/// lazy expiry in <c>HoldSlot</c> (overdue holds of a field and of a player). The conditional UPDATE is the guard:
/// whoever gets the row publishes <see cref="BookingExpiredV1"/>, everyone else gets 0 rows and does nothing.
/// Runs inside the caller's transaction; the events go to the outbox of that transaction.
/// </summary>
internal sealed class HoldExpiry(BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox)
{
    private const string Transition = """
        UPDATE bookings.bookings
        SET status = 'Expired', version = version + 1, updated_at = @now
        WHERE status = 'Held' AND hold_expires_at <= @now AND
        """;

    /// <summary>Timer: this booking, if it is still an overdue hold.</summary>
    public Task<int> ExpireAsync(Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RunAsync("id = @booking", now, cancellationToken, ("booking", bookingId));

    /// <summary>HoldSlot: overdue holds that would block this field's slot or this player's limit.</summary>
    public Task<int> ExpireOverdueAsync(Guid fieldId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RunAsync("(field_id = @field OR held_by = @user)", now, cancellationToken, ("field", fieldId), ("user", userId));

    private async Task<int> RunAsync(
        string filter, DateTimeOffset now, CancellationToken cancellationToken, params (string Name, Guid Value)[] parameters)
    {
        var transaction = (NpgsqlTransaction)(db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Hold expiry must run inside the caller's transaction.")).GetDbTransaction();

        var expired = new List<(Guid Id, long Version)>();
        await using (var command = new NpgsqlCommand($"{Transition} {filter} RETURNING id, version", transaction.Connection, transaction))
        {
            command.Parameters.AddWithValue("now", now.ToUniversalTime());
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                expired.Add((reader.GetGuid(0), reader.GetInt64(1)));
            }
        }

        foreach (var (id, version) in expired)
        {
            await outbox.PublishAsync(new BookingExpiredV1(Guid.NewGuid(), now, version, id));
        }

        return expired.Count;
    }
}
