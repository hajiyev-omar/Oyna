namespace Players.Contracts;

/// <summary>A player has a photo that staff can compare. Access: issues the tickets that waited for it.</summary>
/// <param name="Version">Unix milliseconds of the photo: a profile has no counter, and later photos have later times.</param>
/// <param name="Status">AutoChecked or ManualReview.</param>
public sealed record PlayerSelfieAcceptedV1(
    Guid EventId, DateTimeOffset OccurredAt, long Version, Guid PlayerId, string Status);
