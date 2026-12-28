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

    /// <summary>
    /// The file of the photo, or null. The caller has checked who may see it: photos are for the player, admins, and staff at
    /// the entry.
    /// </summary>
    Task<PlayerPhoto?> OpenPhotoAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>What these matches did to the rating of the player, by match id. Matches that changed nothing are absent.</summary>
    Task<IReadOnlyDictionary<Guid, MatchRatingChange>> GetRatingChangesAsync(
        Guid playerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);
}

/// <param name="Kind">Match, LateLeave or NoShow.</param>
/// <param name="Delta">Null, as <paramref name="Before"/> and <paramref name="After"/>, while <paramref name="IsNew"/>.</param>
/// <param name="IsNew">The player was new at that moment. Such a change stays hidden for ever.</param>
public sealed record MatchRatingChange(string Kind, int? Delta, int? Before, int? After, bool IsNew);

/// <summary>The receiver disposes the stream.</summary>
public sealed record PlayerPhoto(Stream Content, string ContentType);

/// <param name="Rating">Null while <paramref name="IsNew"/>.</param>
/// <param name="IsNew">Fewer rated matches than a rating needs to be shown.</param>
public sealed record PlayerSummary(string Name, string Position, string District, int? Rating, bool IsNew, bool HasPhoto);
