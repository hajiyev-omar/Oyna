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

/// <summary>S1: a player has a place. Access: issues the ticket. Carries what the ticket needs, so nobody asks back.</summary>
/// <param name="Source">Captain, Join, Request, Invite or WrittenIn.</param>
public sealed record SeatTakenV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid SeatId,
    Guid MatchId,
    Guid BookingId,
    Guid PlayerId,
    string Source,
    Guid FieldId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt);

/// <summary>S2 to S5: the place is free, or the match is cancelled. Access: revokes the ticket. Can overtake <see cref="SeatTakenV1"/>.</summary>
/// <param name="Reason">Left, Removed, Blocked or Cancelled.</param>
public sealed record SeatReleasedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid SeatId,
    Guid MatchId,
    Guid BookingId,
    Guid PlayerId,
    string Reason,
    Guid FieldId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt);

/// <summary>
/// The result of a match cannot change any more. Players: the rating of the match and the penalties, once per player and match.
/// Also sent for a match that was full late and was cancelled at the gathering deadline: then only with those who left late.
/// </summary>
/// <param name="Source">Agreed, Timeout, Admin, NoResult or NotGathered. The last two have no score.</param>
/// <param name="SideA">The side of the captain of the match. Both sides are empty when they were never confirmed.</param>
/// <param name="LateLeavers">Left after the free time, and nobody took the place.</param>
public sealed record MatchResultFinalizedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid MatchId,
    Guid BookingId,
    string Source,
    int? ScoreA,
    int? ScoreB,
    IReadOnlyList<ResultPlayer> SideA,
    IReadOnlyList<ResultPlayer> SideB,
    IReadOnlyList<Guid> LateLeavers,
    IReadOnlyList<Guid> NoShows);

/// <param name="EnteredBy">Qr or Manual; null when the player did not enter.</param>
public sealed record ResultPlayer(Guid PlayerId, string? EnteredBy);
