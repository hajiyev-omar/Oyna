using SharedKernel;

namespace Access.Domain;

/// <summary>Codes are part of docs/api/access.yaml: change them there first.</summary>
internal static class AccessErrors
{
    // ---- O-11 ----

    public static readonly Error ComplexNotFound = Error.NotFound("Access.ComplexNotFound", "No such complex of yours.");

    public static readonly Error StaffNotFound = Error.NotFound("Access.StaffNotFound", "No such person at your complexes.");

    public static readonly Error AlreadyStaff = Error.Conflict(
        "Access.AlreadyStaff", "This number works at the complex with another name or role.");

    // ---- M-25 ----

    public static readonly Error TicketNotFound = Error.NotFound("Access.TicketNotFound", "You were never in this match.");

    public static readonly Error NotReady = Error.Conflict("Access.NotReady", "The ticket is being made. Retry in a moment.");

    // ---- the scanner ----

    public static readonly Error NotYourComplex = Error.Forbidden("Access.NotYourComplex", "You do not work at this complex.");

    public static readonly Error PhotoNotFound = Error.NotFound("Access.PhotoNotFound", "No such player in a match of today.");

    public static readonly Error MatchNotFound = Error.NotFound("Access.MatchNotFound", "No such match.");

    public static readonly Error PlayerNotInMatch = Error.NotFound("Access.PlayerNotInMatch", "This player has no place in the match.");

    public static readonly Error CheckInNotFound = Error.NotFound("Access.CheckInNotFound", "No such scan.");

    public static readonly Error RequestIdReused = Error.Conflict(
        "Access.RequestIdReused", "This requestId was used with other data.");

    // ---- S-03 ----

    public static readonly Error CodeInvalid = Error.Conflict("Access.CodeInvalid", "This is not a ticket of Oyna.");

    public static readonly Error CodeExpired = Error.Conflict("Access.CodeExpired", "The code is old. The player opens the ticket again.");

    public static readonly Error WrongComplex = Error.Conflict("Access.WrongComplex", "The ticket is for another complex.");

    public static readonly Error MatchCancelled = Error.Conflict("Access.MatchCancelled", "The match is cancelled.");

    public static readonly Error PlayerBlocked = Error.Conflict("Access.PlayerBlocked", "The player is blocked and lost the place.");

    public static readonly Error TicketRevoked = Error.Conflict("Access.TicketRevoked", "The player is not in the match any more.");

    public static readonly Error WrongDay = Error.Conflict("Access.WrongDay", "The match is on another day.");

    public static readonly Error TooEarly = Error.Conflict("Access.TooEarly", "The entry is not open yet.");

    public static readonly Error MatchOver = Error.Conflict("Access.MatchOver", "The match has ended.");

    public static readonly Error PhotoMissing = Error.Conflict("Access.PhotoMissing", "The player has no photo to compare.");

    public static readonly Error OwnEntry = Error.Conflict("Access.OwnEntry", "Another staff member lets you in.");

    public static readonly Error TicketUsed = Error.Conflict("Access.TicketUsed", "The player has entered already.");

    // ---- S-01b ----

    public static readonly Error TooOld = Error.Conflict("Access.TooOld", "Entries are taken for 24 hours.");

    public static readonly Error InvalidTime = Error.Conflict("Access.InvalidTime", "The entry is in the future.");

    // ---- decisions ----

    public static readonly Error ScanExpired = Error.Conflict("Access.ScanExpired", "The scan is too old. Scan again.");

    public static readonly Error AlreadyDecided = Error.Conflict("Access.AlreadyDecided", "This scan has another decision.");

    public static readonly Error NotEnteredYet = Error.Conflict("Access.NotEnteredYet", "The player has not entered yet: confirm the entry.");

    public static Error Revoked(RevokeReason reason) => reason switch
    {
        RevokeReason.Cancelled => MatchCancelled,
        RevokeReason.Blocked => PlayerBlocked,
        _ => TicketRevoked,
    };
}
