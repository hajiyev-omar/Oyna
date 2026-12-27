namespace Championships.Contracts;

/// <summary>The admin wants this hour for a game. Bookings: T12, the hour it had before is free again in the same moment.</summary>
/// <param name="Version">Number of the request, grows with every change of the time of this game.</param>
public sealed record GameSlotRequestedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid GameId,
    Guid FieldId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt);

/// <summary>The game does not need its hour any more. Bookings: T13. Can overtake the request.</summary>
/// <param name="Version">Number of the request, as above.</param>
public sealed record GameSlotReleasedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid GameId);

/// <summary>A result was entered, corrected or removed. Carries all there is, so only the last one counts. Teams: the rating.</summary>
/// <param name="Version">Number of the result, grows with every change of it.</param>
/// <param name="ScoreA">Null like <paramref name="ScoreB"/> when the game does not count: a technical defeat or a removed result.</param>
public sealed record GameResultChangedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid GameId,
    Guid TeamA,
    Guid TeamB,
    int? ScoreA,
    int? ScoreB);
