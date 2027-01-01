namespace Access.Contracts;

/// <summary>Read-only facade of Access.</summary>
public interface IAccessQueries
{
    /// <summary>
    /// Whether this person works at any complex now. The truth behind the role Staff: <see cref="StaffChangedV1"/> only says
    /// that it is time to ask.
    /// </summary>
    Task<bool> IsStaffAsync(Guid userId, string phone, CancellationToken cancellationToken);

    /// <summary>The complexes where this person works now, as <see cref="IsStaffAsync"/> knows them.</summary>
    Task<IReadOnlyList<StaffPlace>> GetPlacesOfStaffAsync(Guid userId, string? phone, CancellationToken cancellationToken);

    /// <summary>
    /// Whether staff let this player in to this match. Ask under the lock of the player: the entry is confirmed under the
    /// same one.
    /// </summary>
    Task<bool> HasEnteredAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken);

    /// <summary>
    /// Who entered and who did not come. Every match that was asked for is in the answer. Entries made without internet come
    /// up to a day later, no-shows some hours after the match.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, MatchAttendance>> GetAttendanceAsync(
        IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);

    /// <summary>All no-shows of the player, newest match first.</summary>
    Task<IReadOnlyList<PlayerNoShow>> GetNoShowsOfAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>How many no-shows each player has, as <see cref="GetNoShowsOfAsync"/> lists them. Players without any are absent.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountNoShowsAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken);

    /// <summary>
    /// Complexes where the player has played: staff confirmed the entry by QR, and the match was over at <paramref name="now"/>. An entry by
    /// hand proves less and does not count, nor does one in a match that was cancelled before its start.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetPlayedComplexesAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <param name="Entries">One per player, by time. Entering again is not here.</param>
/// <param name="NoShows">Ids of the players.</param>
public sealed record MatchAttendance(IReadOnlyList<MatchEntry> Entries, IReadOnlyList<Guid> NoShows);

/// <param name="Method">Qr or Manual.</param>
/// <param name="ManualReason">PhoneOff, NoPhone, CodeNotRead or Other; null for Qr.</param>
/// <param name="IsOffline">Made without internet and sent later.</param>
public sealed record MatchEntry(
    Guid PlayerId, DateTimeOffset EnteredAt, string Method, string? ManualReason, bool IsOffline, string StaffName);

/// <param name="IsManager">False: may only scan.</param>
public sealed record StaffPlace(Guid ComplexId, bool IsManager);

public sealed record PlayerNoShow(Guid MatchId, DateTimeOffset StartsAt);
