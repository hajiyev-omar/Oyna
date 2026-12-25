namespace Matches.Contracts;

/// <summary>A match was created from a held slot. Bookings: T2, the booking is confirmed.</summary>
/// <param name="Version">Version of the match, here and below.</param>
public sealed record MatchCreatedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid MatchId,
    Guid BookingId,
    Guid CaptainId);

/// <summary>Matches has cancelled the match itself. Bookings: T9, the slot is free again.</summary>
/// <param name="Reason">ByCaptain or NotGathered.</param>
public sealed record MatchCancelledV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid MatchId,
    Guid BookingId,
    string Reason);
