namespace Bookings.Domain;

internal enum BookingStatus
{
    Held,
    Confirmed,
    Completed,
    Expired,
    Cancelled,
}

internal enum BookingKind
{
    Match,
    OwnerBlock,

    /// <summary>The hour of a game of a championship: nobody holds it, and it has no match.</summary>
    Championship,
}

internal enum CancelReason
{
    ByCaptain,
    NotGathered,
    ByOwner,
    ByAdmin,
}
