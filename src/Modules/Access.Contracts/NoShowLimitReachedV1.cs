namespace Access.Contracts;

/// <summary>A player did not come to as many matches in 30 days as the settings allow. Identity: blocks for some days.</summary>
/// <param name="Version">Unix time in milliseconds.</param>
public sealed record NoShowLimitReachedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid PlayerId,
    int NoShows);
