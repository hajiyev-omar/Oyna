using Bookings.Data;
using Bookings.Domain;
using Championships.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Bookings.Features.Owner;

/// <summary>A booking that takes its hour now.</summary>
/// <param name="Match">Null for the other kinds, for a hold, and for a moment while the match is being saved.</param>
internal sealed record LiveBooking(Booking Booking, BookedMatch? Match)
{
    public Span Time => Span.Of(Booking.Period);

    /// <summary>A hold without a match. With one it is only waiting for the event that confirms it.</summary>
    public bool IsHold => Booking.Status == BookingStatus.Held && Match is null;

    /// <summary>Held, Match, Own or Game.</summary>
    public string Kind => Booking.Kind switch
    {
        BookingKind.Own => "Own",
        BookingKind.Championship => "Game",
        _ => IsHold ? "Held" : "Match",
    };
}

/// <summary>The bookings of fields as they are now, also when an event or a timer is still on its way.</summary>
internal sealed class OccupiedTime(BookingsDbContext db, IMatchesQueries matches, IChampionshipsQueries championships)
{
    /// <summary>By time. Without overdue holds and without bookings whose match is cancelled already.</summary>
    public async Task<IReadOnlyList<LiveBooking>> ReadAsync(
        IReadOnlyCollection<Guid> fieldIds, Span time, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var period = time.ToRange();
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => fieldIds.Contains(b.FieldId) && b.Period.Overlaps(period)
                && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Expired)
            .OrderBy(b => b.Period.LowerBound).ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);
        var ofBookings = await matches.GetOfBookingsAsync(
            [.. bookings.Where(b => b.Kind == BookingKind.Match).Select(b => b.Id)], cancellationToken);
        return
        [
            .. bookings.Select(b => new LiveBooking(b, ofBookings.GetValueOrDefault(b.Id)))
                .Where(b => b.Match is { } match ? match.CancelReason is null : !b.IsHold || b.Booking.HoldExpiresAt > now),
        ];
    }

    /// <summary>By the id of the booking.</summary>
    public async Task<IReadOnlyDictionary<Guid, GameCard>> GamesAsync(
        IEnumerable<Booking> bookings, CancellationToken cancellationToken)
    {
        var ids = bookings.Where(b => b.Kind == BookingKind.Championship).Select(b => b.Id).ToList();
        var slots = await db.GameSlots.AsNoTracking()
            .Where(s => s.BookingId != null && ids.Contains(s.BookingId.Value))
            .ToDictionaryAsync(s => s.GameId, s => s.BookingId!.Value, cancellationToken);
        var games = await championships.GetGamesAsync(slots.Keys, cancellationToken);
        return games.ToDictionary(g => slots[g.Key], g => g.Value);
    }
}

internal sealed record GameDto(string ChampionshipName, string? TeamA, string? TeamB)
{
    public static GameDto? Of(GameCard? game) => game is null ? null : new GameDto(game.ChampionshipName, game.TeamA, game.TeamB);
}
