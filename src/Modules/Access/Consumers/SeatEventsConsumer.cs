using Access.Data;
using Access.Domain;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;

namespace Access.Consumers;

/// <summary>
/// A seat → a ticket. The events come twice and in any order: a seat has one ticket for ever, and a revoked one never comes
/// back. Until the player has a photo the ticket waits (F20).
/// </summary>
internal sealed class SeatEventsConsumer(
    AccessDbContext db, IFieldsQueries fields, IPlayersQueries players, TicketCodes codes, TimeProvider clock)
{
    public async Task HandleAsync(SeatTakenV1 message, CancellationToken cancellationToken)
    {
        var complexId = await ComplexOfAsync(message.FieldId, cancellationToken);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO access.tickets
                (id, seat_id, match_id, booking_id, field_id, complex_id, player_id, status, starts_at, valid_from, valid_until, created_at)
            VALUES ({Guid.NewGuid()}, {message.SeatId}, {message.MatchId}, {message.BookingId}, {message.FieldId}, {complexId},
                {message.PlayerId}, 'Pending', {message.StartsAt}, {message.EntryOpensAt}, {message.EndsAt}, {message.OccurredAt})
            ON CONFLICT (seat_id) DO NOTHING
            """, cancellationToken);

        // After the row is saved: a photo that comes now finds the ticket, one that came before is seen here.
        var summaries = await players.GetSummariesAsync([message.PlayerId], cancellationToken);
        if (summaries.GetValueOrDefault(message.PlayerId) is { HasPhoto: true })
        {
            await IssueAsync(db.Tickets.Where(t => t.SeatId == message.SeatId), cancellationToken);
        }
    }

    public async Task HandleAsync(SeatReleasedV1 message, CancellationToken cancellationToken)
    {
        var complexId = await ComplexOfAsync(message.FieldId, cancellationToken);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO access.tickets
                (id, seat_id, match_id, booking_id, field_id, complex_id, player_id, status, starts_at, valid_from, valid_until, created_at,
                 revoke_reason, revoked_at)
            VALUES ({Guid.NewGuid()}, {message.SeatId}, {message.MatchId}, {message.BookingId}, {message.FieldId}, {complexId},
                {message.PlayerId}, 'Revoked', {message.StartsAt}, {message.EntryOpensAt}, {message.EndsAt}, {message.OccurredAt},
                {message.Reason}, {message.OccurredAt})
            ON CONFLICT (seat_id) DO UPDATE
                SET status = 'Revoked', revoke_reason = excluded.revoke_reason, revoked_at = excluded.revoked_at
                WHERE tickets.status <> 'Revoked'
            """, cancellationToken);
    }

    public Task HandleAsync(PlayerSelfieAcceptedV1 message, CancellationToken cancellationToken) =>
        IssueAsync(
            db.Tickets.Where(t => t.PlayerId == message.PlayerId && t.ValidUntil > clock.GetUtcNow()), cancellationToken);

    private Task IssueAsync(IQueryable<Ticket> tickets, CancellationToken cancellationToken)
    {
        short? keyId = codes.CurrentKeyId;
        return tickets.Where(t => t.Status == TicketStatus.Pending).ExecuteUpdateAsync(
            s => s.SetProperty(t => t.Status, TicketStatus.Issued).SetProperty(t => t.KeyId, keyId), cancellationToken);
    }

    private async Task<Guid> ComplexOfAsync(Guid fieldId, CancellationToken cancellationToken) =>
        (await fields.GetFieldCardAsync(fieldId, cancellationToken))?.ComplexId
        ?? throw new InvalidOperationException($"A match on an unknown field {fieldId}.");
}
