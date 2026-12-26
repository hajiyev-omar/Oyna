namespace Identity.Contracts;

/// <summary>
/// An admin or the platform blocked a user. Matches: when <paramref name="RemoveFromMatches"/>, frees the places of the user
/// in matches that start before the block ends.
/// </summary>
/// <param name="Version">The session version of the user.</param>
/// <param name="BlockedUntil">Null: for good.</param>
public sealed record UserBlockedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid UserId,
    DateTimeOffset? BlockedUntil,
    bool RemoveFromMatches);
