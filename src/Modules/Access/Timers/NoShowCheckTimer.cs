using Access.Contracts;
using Access.Data;
using Common.Data;
using Identity.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Settings.Contracts;
using Wolverine.EntityFrameworkCore;

namespace Access.Timers;

/// <summary>
/// Timer <c>NoShowCheck</c>, some hours after the end of a match, so entries made without internet are here. Who had a place and
/// did not enter gets one no-show. Not counted: who left or was removed, a friend written in without being asked, a player
/// blocked at the start, and a match where nobody was let in, because that field does not scan.
/// </summary>
internal sealed class NoShowCheckTimer(
    AccessDbContext db,
    IDbContextOutbox<AccessDbContext> outbox,
    IMatchesQueries matches,
    IIdentityQueries identity,
    ISettingsQueries settings,
    IServiceScopeFactory scopes,
    TimeProvider clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public async Task RunAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        if (await matches.GetRosterOfBookingAsync(bookingId, cancellationToken) is not { IsCancelled: false } match)
        {
            return;
        }

        var entered = await db.CheckIns.EntriesOf(bookingId).Select(c => c.PlayerId).ToListAsync(cancellationToken);
        if (entered.Count == 0)
        {
            return;
        }

        var missing = match.Seats.Where(s => !s.IsWrittenIn).Select(s => s.PlayerId).Except(entered).ToList();
        var blocked = await identity.FindBlockedAtAsync(missing, match.StartsAt, cancellationToken);
        var limit = (await settings.GetCurrentAsync(cancellationToken)).AutoBlockNoShows;
        foreach (var playerId in missing.Where(id => !blocked.Contains(id)))
        {
            // An outbox sends its messages once, so every player needs a scope of their own.
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<NoShowCheckTimer>().RecordAsync(match, playerId, limit, cancellationToken);
        }
    }

    private async Task RecordAsync(MatchRoster match, Guid playerId, int limit, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.LockPlayerAsync(playerId, cancellationToken);
        if (await db.CheckIns.EntriesOf(match.BookingId).AnyAsync(c => c.PlayerId == playerId, cancellationToken))
        {
            return;   // sent from a phone just now
        }

        var now = clock.GetUtcNow();
        var added = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO access.no_shows (match_id, player_id, starts_at, recorded_at)
            VALUES ({match.MatchId}, {playerId}, {match.StartsAt}, {now})
            ON CONFLICT DO NOTHING
            """, cancellationToken);
        if (added == 0)
        {
            return;
        }

        var since = now - Window;
        var counted = db.NoShows.Where(n =>
            n.PlayerId == playerId && n.StartsAt >= since && n.VoidedAt == null && n.BlockId == null);
        var count = await counted.CountAsync(cancellationToken);
        if (count >= limit)
        {
            Guid? eventId = Guid.NewGuid();
            await counted.ExecuteUpdateAsync(s => s.SetProperty(n => n.BlockId, eventId), cancellationToken);
            await outbox.PublishAsync(new NoShowLimitReachedV1(eventId.Value, now, now.ToUnixTimeMilliseconds(), playerId, count));
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
    }
}
