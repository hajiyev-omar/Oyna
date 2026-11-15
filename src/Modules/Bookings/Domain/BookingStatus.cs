namespace Bookings.Domain;

internal enum BookingStatus
{
    Held,
    Collecting,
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
    CollectionFailed,
    ByCaptain,
    ByOwner,
    ByAdmin,
}
