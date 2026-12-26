namespace Matches.Contracts;

/// <summary>Read-only facade of Matches for other modules.</summary>
public interface IMatchesQueries
{
    /// <summary>Matches where the player has a seat and that are not over. Ask under the lock of the player.</summary>
    Task<IReadOnlyList<ActiveMatch>> GetActiveMatchesAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>Which of the bookings have a match, in any state. Their holds are not Bookings' to expire or release.</summary>
    Task<IReadOnlySet<Guid>> FindBookingsWithMatchAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);

    /// <summary>Null when there is no such match.</summary>
    Task<MatchRoster?> GetRosterAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>Null when the booking has no match.</summary>
    Task<MatchRoster?> GetRosterOfBookingAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>Matches that start on these fields from <paramref name="from"/> until before <paramref name="to"/>, soonest first, without cancelled ones.</summary>
    Task<IReadOnlyList<MatchRoster>> FindRostersAsync(
        IReadOnlyCollection<Guid> fieldIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public sealed record ActiveMatch(
    Guid MatchId,
    Guid BookingId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string ComplexName,
    string FieldName,
    bool IsCaptain);

/// <summary>A match with the players who have a place now. A finished match keeps its players, a cancelled one has none.</summary>
/// <param name="Format">5x5, 6x6, 7x7, 8x8 or 11x11.</param>
/// <param name="Seats">By place.</param>
public sealed record MatchRoster(
    Guid MatchId,
    Guid BookingId,
    Guid FieldId,
    string FieldName,
    string ComplexName,
    string Format,
    Guid CaptainId,
    bool IsCancelled,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt,
    IReadOnlyList<RosterSeat> Seats);

/// <param name="Side">A or B; null until the captain confirms the sides.</param>
/// <param name="IsWrittenIn">The captain gave the place without asking the player.</param>
public sealed record RosterSeat(Guid SeatId, Guid PlayerId, string? Side, bool IsWrittenIn);
