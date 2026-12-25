namespace Matches.Contracts;

/// <summary>Read-only facade of Matches for other modules.</summary>
public interface IMatchesQueries
{
    /// <summary>Matches where the player has a seat and that are not over. Ask under the lock of the player.</summary>
    Task<IReadOnlyList<ActiveMatch>> GetActiveMatchesAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>Which of the bookings have a match, in any state. Their holds are not Bookings' to expire or release.</summary>
    Task<IReadOnlySet<Guid>> FindBookingsWithMatchAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);
}

public sealed record ActiveMatch(Guid MatchId, Guid BookingId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
