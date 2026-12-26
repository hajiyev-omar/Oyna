namespace Access.Contracts;

/// <summary>Read-only facade of Access.</summary>
public interface IAccessQueries
{
    /// <summary>
    /// Whether this person works at any complex now. The truth behind the role Staff: <see cref="StaffChangedV1"/> only says
    /// that it is time to ask.
    /// </summary>
    Task<bool> IsStaffAsync(Guid userId, string phone, CancellationToken cancellationToken);

    /// <summary>
    /// Whether staff let this player in to this match. Ask under the lock of the player: the entry is confirmed under the
    /// same one.
    /// </summary>
    Task<bool> HasEnteredAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken);
}
