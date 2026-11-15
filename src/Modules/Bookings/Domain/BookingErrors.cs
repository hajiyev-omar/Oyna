using SharedKernel;

namespace Bookings.Domain;

internal static class BookingErrors
{
    public static readonly Error InvalidPeriod = Error.Problem(
        "Bookings.InvalidPeriod", "The period is invalid: it must end after it starts and fit the field's grid.");

    public static readonly Error OutsideOpeningHours = Error.Problem(
        "Bookings.OutsideOpeningHours", "The period is outside the field's opening hours.");

    public static readonly Error TooCloseToStart = Error.Problem(
        "Bookings.TooCloseToStart", "It is too late to book this slot.");

    public static readonly Error FieldNotFound = Error.NotFound(
        "Bookings.FieldNotFound", "The field was not found.");

    public static readonly Error SlotTaken = Error.Conflict(
        "Bookings.SlotTaken", "This slot is already taken.");

    public static readonly Error HoldAlreadyActive = Error.Conflict(
        "Bookings.HoldAlreadyActive", "You already hold a slot that is waiting for payment.");

    public static readonly Error TooManyActiveBookings = Error.Conflict(
        "Bookings.TooManyActiveBookings", "You have too many bookings that are waiting for payment or collecting.");

    public static readonly Error RequestPayloadMismatch = Error.Conflict(
        "Bookings.RequestPayloadMismatch", "This request id was already used with a different request.");
}
