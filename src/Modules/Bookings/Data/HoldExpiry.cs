using System.Linq.Expressions;
using Bookings.Contracts;
using Bookings.Domain;
using Common.Data;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// T3 <c>Held → Expired</c>, the one place that decides it. Used by the <c>HoldExpired</c> timer (one booking) and by
/// lazy expiry in <c>HoldSlot</c> (overdue holds of a field and of a player). The conditional UPDATE is the guard:
/// whoever gets the row publishes <see cref="BookingExpiredV1"/>, everyone else gets 0 rows and does nothing.
/// A hold that already has a match is left alone: <c>MatchCreatedV1</c> is on its way and confirms it, however late.
/// Runs inside the caller's transaction, under the lock of the field or of the player: <c>CreateMatch</c> takes both.
/// </summary>
internal sealed class HoldExpiry(BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, IMatchesQueries matches)
{
    private const string Transition = """
        UPDATE bookings.bookings
        SET status = 'Expired', version = version + 1, updated_at = @now
        WHERE status = 'Held' AND hold_expires_at <= @now AND id = ANY(@ids)
        RETURNING id, version
        """;

    /// <summary>Timer: this booking, if it is still an overdue hold. Takes the lock of its field.</summary>
    public async Task<int> ExpireAsync(Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var fieldId = await db.Bookings.Where(b => b.Id == bookingId).Select(b => b.FieldId).SingleOrDefaultAsync(cancellationToken);
        await db.Database.LockFieldAsync(fieldId, cancellationToken);
        return await RunAsync(b => b.Id == bookingId, now, cancellationToken);
    }

    /// <summary>HoldSlot: overdue holds that would block this field's slot or this player's limit.</summary>
    public Task<int> ExpireOverdueAsync(Guid fieldId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RunAsync(b => b.FieldId == fieldId || b.HeldBy == userId, now, cancellationToken);

    /// <summary>The hour of a game: overdue holds of the field. The caller has its lock.</summary>
    public Task<int> ExpireOverdueAsync(Guid fieldId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RunAsync(b => b.FieldId == fieldId, now, cancellationToken);

    private async Task<int> RunAsync(Expression<Func<Booking, bool>> filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var transaction = (NpgsqlTransaction)(db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Hold expiry must run inside the caller's transaction.")).GetDbTransaction();

        var overdue = await db.Bookings
            .Where(b => b.Status == BookingStatus.Held && b.HoldExpiresAt <= now)
            .Where(filter)
            .Select(b => b.Id)
            .ToListAsync(cancellationToken);
        if (overdue.Count == 0)
        {
            return 0;
        }

        var withMatch = await matches.FindBookingsWithMatchAsync(overdue, cancellationToken);
        var expired = new List<(Guid Id, long Version)>();
        await using (var command = new NpgsqlCommand(Transition, transaction.Connection, transaction))
        {
            command.Parameters.AddWithValue("now", now.ToUniversalTime());
            command.Parameters.AddWithValue("ids", overdue.Where(id => !withMatch.Contains(id)).ToArray());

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
