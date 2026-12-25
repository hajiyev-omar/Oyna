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
}

internal enum CancelReason
{
    ByCaptain,
    NotGathered,
    ByOwner,
    ByAdmin,
}
