namespace Players.Contracts;

/// <summary>Read-only facade of Players. Nothing here tells how experienced a player said they are.</summary>
public interface IPlayersQueries
{
    /// <summary>By user id. Users without a profile are absent.</summary>
    Task<IReadOnlyDictionary<Guid, PlayerSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Ids of the users whose name contains the text, at most <paramref name="limit"/>, in no order. Ask for one more
    /// than you can use to learn that there are too many.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindIdsByNameAsync(string text, int limit, CancellationToken cancellationToken);

    /// <summary>Which of the players are friends of this one now. An unanswered request does not count.</summary>
    Task<IReadOnlySet<Guid>> FindFriendsAsync(
        Guid userId, IReadOnlyCollection<Guid> among, CancellationToken cancellationToken);
}

/// <param name="Rating">Null while <paramref name="IsNew"/>.</param>
/// <param name="IsNew">Fewer rated matches than a rating needs to be shown.</param>
public sealed record PlayerSummary(string Name, string Position, string District, int? Rating, bool IsNew, bool HasPhoto);
