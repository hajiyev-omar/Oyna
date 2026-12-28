using Bookings.Contracts;
using Identity.Contracts;
using Matches.Domain;
using Matches.Facade;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using SharedKernel;

namespace Matches.Data;

/// <summary>
/// S1: every way into a match ends here, whoever asked. Runs inside <see cref="MatchStore.ChangeAsync"/> with the player
/// locked, so a player who joins several matches at the same moment cannot pass the limit.
/// </summary>
internal sealed class Admission(
    MatchesDbContext db, IBookingsQueries bookings, IIdentityQueries identity, ISettingsQueries settings, TimeProvider clock)
{
    /// <summary>The player takes a place; their request or invitation is over.</summary>
    public async Task<Result> AdmitAsync(
        Lobby lobby, Guid playerId, SeatSource source, bool isNew, OpenJoin? open, CancellationToken cancellationToken)
    {
        if (await CheckAsync(lobby, playerId, cancellationToken) is { } refused)
        {
            return refused;
        }

        var seat = lobby.Take(playerId, source, isNew, clock.GetUtcNow());
        if (seat.IsFailure)
        {
            return seat;
        }

        db.Seats.Add(seat.Value);
        if (open is not null)
        {
            db.OpenJoins.Remove(open);
        }

        if (lobby.IsFull)
        {
            var waiting = await db.OpenJoins
                .Where(j => j.MatchId == lobby.Match.Id && j.Kind == JoinKind.Request && !j.IsClosed && j.PlayerId != playerId)
                .ToListAsync(cancellationToken);
            waiting.ForEach(j => j.IsClosed = true);
        }

        return Result.Success();
    }

    /// <summary>A free place, and a player who can take one more match at this time. Also asked before a request is saved.</summary>
    public async Task<Error?> CheckAsync(Lobby lobby, Guid playerId, CancellationToken cancellationToken)
    {
        if (lobby.IsFull)
        {
            return MatchesErrors.MatchFull;
        }

        // Somebody else may be giving the place: the captain accepts an old request or writes in a friend.
        if ((await identity.FindBlockedAtAsync([playerId], lobby.Match.StartsAt, cancellationToken)).Count > 0)
        {
            return MatchesErrors.PlayerBlocked;
        }

        var platform = await settings.GetCurrentAsync(cancellationToken);
        var busy = await db.ActiveMatchesOf(playerId, clock.GetUtcNow())
            .Select(m => new { m.BookingId, m.StartsAt, m.EndsAt })
            .ToListAsync(cancellationToken);
        if (await bookings.GetLiveHoldOfAsync(playerId, cancellationToken) is { } hold
            && !await db.Matches.AnyAsync(m => m.BookingId == hold.BookingId, cancellationToken))
        {
            busy.Add(new { hold.BookingId, hold.StartsAt, hold.EndsAt });
        }

        var match = lobby.Match;
        return busy.Count >= platform.ActiveMatchLimit ? MatchesErrors.TooManyActiveMatches
            : busy.Any(b => b.StartsAt < match.EndsAt && match.StartsAt < b.EndsAt) ? MatchesErrors.TimeOverlap
            : null;
    }
}

internal static class OpenJoinReads
{
    public static Task<OpenJoin?> OpenJoinAsync(
        this MatchesDbContext db, Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        db.OpenJoins.SingleOrDefaultAsync(j => j.MatchId == matchId && j.PlayerId == playerId, cancellationToken);
}
