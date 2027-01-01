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

    /// <summary>
    /// The matches of these bookings by the id of the booking, cancelled ones too. Under the lock of the field the answer about a
    /// cancellation is final: whoever cancels a match holds the same lock.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, BookedMatch>> GetOfBookingsAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);

    /// <summary>
    /// How many finished matches each player has, as <see cref="PlayerHistory.FinishedMatches"/> counts them. Players without any are absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> CountFinishedAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken);

    /// <summary>What an admin sees about a player on A-08. The lists begin at <paramref name="since"/>, the numbers do not.</summary>
    Task<PlayerHistory> GetHistoryAsync(Guid playerId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Disputes that wait for the decision of an admin.</summary>
    Task<int> CountOpenDisputesAsync(CancellationToken cancellationToken);
}

/// <param name="FinishedMatches">Where the player had a place to the end, whether they came or not.</param>
/// <param name="Complaints">How often others said that somebody else played as this player.</param>
public sealed record PlayerHistory(
    int FinishedMatches, int Complaints, IReadOnlyList<PlayerMatch> Matches, IReadOnlyList<PlayerComplaint> RecentComplaints);

/// <param name="LeftLate">Left without a replacement, so not among <see cref="PlayerHistory.FinishedMatches"/>.</param>
public sealed record PlayerMatch(Guid MatchId, DateTimeOffset StartsAt, string ComplexName, bool LeftLate);

/// <param name="Decision">Rejected or NoResult; null while it is open.</param>
public sealed record PlayerComplaint(
    Guid DisputeId, DateTimeOffset OpenedAt, Guid MatchId, DateTimeOffset StartsAt, string ComplexName, string? Decision);

/// <param name="CancelReason">ByCaptain, NotGathered, ByOwner, ByAdmin or HoldExpired; null while it is not cancelled.</param>
/// <param name="Players">By place. Of a cancelled match those who were in it then.</param>
public sealed record BookedMatch(
    Guid MatchId,
    Guid CaptainId,
    int Capacity,
    DateTimeOffset GatherDeadline,
    DateTimeOffset EntryOpensAt,
    string? CancelReason,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<Guid> Players);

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
