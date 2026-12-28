using Access.Data;
using Access.Domain;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>Whom staff see: the name and the photo to compare.</summary>
internal sealed record PlayerAtGate(Guid Id, string Name, string Position, bool HasPhoto);

/// <summary>The body of docs/api/access.yaml <c>Entry</c>.</summary>
internal sealed record EntryDto(Guid CheckInId, DateTimeOffset EnteredAt);

/// <summary>
/// The questions every way in has to answer: scan, confirm, by hand and without internet. Ask about the place under the
/// lock of the player: Matches takes the same one before a player loses a place, so nobody is let in who is leaving.
/// </summary>
internal sealed class Gate(AccessDbContext db, IMatchesQueries matches, IPlayersQueries players)
{
    /// <summary>Null when the entry is open. A match on another day says so instead of "too early" or "over".</summary>
    public static Error? CheckTime(DateTimeOffset startsAt, DateTimeOffset opensAt, DateTimeOffset endsAt, DateTimeOffset now) =>
        now >= opensAt && now < endsAt ? null
        : WorkingDay.Of(startsAt) != WorkingDay.Of(now) ? AccessErrors.WrongDay.WithDetail("startsAt", startsAt)
        : now < opensAt ? AccessErrors.TooEarly.WithDetail("opensAt", opensAt)
        : AccessErrors.MatchOver;

    /// <summary>
    /// The match when the player has a place in it now. Matches decides: the event that revokes the ticket may still be on
    /// the way. The ticket tells only why the place is gone.
    /// </summary>
    public async Task<Result<MatchRoster>> RequireSeatAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken)
    {
        var match = await matches.GetRosterAsync(matchId, cancellationToken);
        if (match is null)
        {
            return AccessErrors.MatchNotFound;
        }

        if (match.Seats.Any(s => s.PlayerId == playerId))
        {
            return match;
        }

        var reason = await db.Tickets.AsNoTracking()
            .Where(t => t.MatchId == matchId && t.PlayerId == playerId && t.Status == TicketStatus.Revoked)
            .OrderByDescending(t => t.RevokedAt)
            .Select(t => t.RevokeReason)
            .FirstOrDefaultAsync(cancellationToken);
        if (reason is { } known)
        {
            return AccessErrors.Revoked(known);
        }

        var hadSeat = await db.Tickets.AnyAsync(t => t.MatchId == matchId && t.PlayerId == playerId, cancellationToken);
        return !hadSeat ? AccessErrors.PlayerNotInMatch
            : match.IsCancelled ? AccessErrors.MatchCancelled
            : AccessErrors.TicketRevoked;
    }

    public Task<CheckIn?> EntryOfAsync(Guid bookingId, Guid playerId, CancellationToken cancellationToken) =>
        db.CheckIns.EntriesOf(bookingId).SingleOrDefaultAsync(c => c.PlayerId == playerId, cancellationToken);

    public async Task<PlayerAtGate> PlayerAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var summary = (await players.GetSummariesAsync([playerId], cancellationToken))[playerId];   // players of a match have a profile
        return new PlayerAtGate(playerId, summary.Name, summary.Position, summary.HasPhoto);
    }

    public async Task<Error> AboutAsync(Error error, Guid playerId, CancellationToken cancellationToken) =>
        error.WithDetail("player", await PlayerAsync(playerId, cancellationToken));

    /// <param name="again">The row that lets the player in again, if staff decide so.</param>
    public async Task<Error> UsedAsync(CheckIn entry, CheckIn again, MatchRoster match, CancellationToken cancellationToken) =>
        (await AboutAsync(AccessErrors.TicketUsed, entry.PlayerId, cancellationToken))
            .WithDetail("enteredAt", entry.DecidedAt)
            .WithDetail("fieldName", match.FieldName)
            .WithDetail("checkInId", again.Id);
}
