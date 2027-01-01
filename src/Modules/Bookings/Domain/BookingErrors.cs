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

    public static readonly Error TooFarAhead = Error.Problem(
        "Bookings.TooFarAhead", "This slot is too far ahead to book yet.");

    public static readonly Error FieldNotFound = Error.NotFound(
        "Bookings.FieldNotFound", "The field was not found.");

    public static readonly Error SlotTaken = Error.Conflict(
        "Bookings.SlotTaken", "This slot is already taken.");

    public static readonly Error HoldAlreadyActive = Error.Conflict(
        "Bookings.HoldAlreadyActive", "You already hold a slot. Create its match or give it back.");

    public static readonly Error TooManyActiveBookings = Error.Conflict(
        "Bookings.TooManyActiveBookings", "You have too many active matches.");

    public static readonly Error TimeOverlap = Error.Conflict(
        "Bookings.TimeOverlap", "You have a match at this time.");

    public static readonly Error NotReady = Error.Conflict(
        "Bookings.NotReady", "Your last match is still being saved. Retry in a moment.");

    public static readonly Error HoldNotFound = Error.NotFound(
        "Bookings.HoldNotFound", "You hold no such slot.");

    public static readonly Error HasMatch = Error.Conflict(
        "Bookings.HasMatch", "This slot already has a match. Cancel the match instead.");

    public static readonly Error ComplexNotFound = Error.NotFound("Bookings.ComplexNotFound", "You have no such complex.");

    public static readonly Error BookingNotFound = Error.NotFound("Bookings.BookingNotFound", "No such booking.");

    public static readonly Error ClosingNotFound = Error.NotFound("Bookings.ClosingNotFound", "No such closing.");

    public static readonly Error OwnerOnly = Error.Forbidden("Bookings.OwnerOnly", "Your role at this complex does not allow it.");

    public static readonly Error InThePast = Error.Problem("Bookings.InThePast", "This time is over.");

    public static readonly Error AlreadyStarted = Error.Conflict("Bookings.AlreadyStarted", "The booking has started.");

    public static readonly Error ChampionshipGame = Error.Conflict(
        "Bookings.ChampionshipGame", "Only the admin of the championship can move its games.");

    public static readonly Error WrongKind = Error.Conflict("Bookings.WrongKind", "Another call cancels this kind of booking.");

    public static readonly Error AlreadyClosed = Error.Conflict("Bookings.AlreadyClosed", "A part of this period is closed already.");

    public static readonly Error ClosingOver = Error.Conflict("Bookings.ClosingOver", "The closed period has ended.");

    /// <param name="by">Null for a hold that has run out.</param>
    public static Error AlreadyCancelled(string? by)
    {
        var error = Error.Conflict("Bookings.AlreadyCancelled", "The booking is cancelled already.");
        return by is null ? error : error.WithDetail("cancelledBy", by);
    }

    public static Error DatesChanged(object dates) =>
        Error.Conflict("Bookings.DatesChanged", "Other dates are free now.").WithDetail("dates", dates);

    public static Error PeriodChanged(object affected) =>
        Error.Conflict("Bookings.PeriodChanged", "There are new bookings in this period.").WithDetail("affected", affected);

    public static readonly Error RequestPayloadMismatch = Error.Conflict(
        "Bookings.RequestPayloadMismatch", "This request id was already used with a different request.");
}
