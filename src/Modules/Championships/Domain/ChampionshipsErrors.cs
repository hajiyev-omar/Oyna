using SharedKernel;

namespace Championships.Domain;

/// <summary>Codes are part of docs/api/championships.yaml: change them there first.</summary>
internal static class ChampionshipsErrors
{
    public static readonly Error NotFound = Error.NotFound("Championships.NotFound", "No such championship.");

    public static readonly Error ApplicationNotFound = Error.NotFound("Championships.ApplicationNotFound", "No such application.");

    public static readonly Error NotCaptain = Error.Forbidden("Championships.NotCaptain", "Only the captain of the team can do this.");

    public static readonly Error VersionConflict = Error.Conflict(
        "Championships.VersionConflict", "The championship was changed meanwhile.");

    public static readonly Error GroupsFormed = Error.Conflict("Championships.GroupsFormed", "The groups are formed already.");

    public static readonly Error ComplexNotFound = Error.Problem("Championships.ComplexNotFound", "No such complex.");

    public static readonly Error CorporateNotAvailable = Error.Conflict(
        "Championships.CorporateNotAvailable", "There are no corporate teams yet, so nobody could apply.");

    public static readonly Error RegistrationClosed = Error.Conflict("Championships.RegistrationClosed", "The registration is closed.");

    public static readonly Error Full = Error.Conflict("Championships.Full", "All places are taken.");

    public static readonly Error AlreadyApplied = Error.Conflict("Championships.AlreadyApplied", "The team has applied already.");

    public static readonly Error SquadSize = Error.Problem("Championships.SquadSize", "The squad has another number of players.");

    public static readonly Error ApplicationDecided = Error.Conflict(
        "Championships.ApplicationDecided", "The application is not waiting any more.");

    public static readonly Error ApplicationsWaiting = Error.Conflict(
        "Championships.ApplicationsWaiting", "Some applications wait for a decision.");

    public static readonly Error NotOverYet = Error.Conflict("Championships.NotOverYet", "The last day has not come yet.");

    public static readonly Error RequestIdReused = Error.Conflict(
        "Championships.RequestIdReused", "This requestId was used with other data.");

    public static readonly Error InvalidCursor = Error.Validation(
        "Validation.Cursor", "Send nextCursor of the page before, unchanged.");

    public static Error WrongStatus(ChampionshipStatus status) =>
        Error.Conflict("Championships.WrongStatus", "The championship has another status.").WithDetail("currentStatus", status.ToString());

    public static Error FieldsLocked(IReadOnlyList<string> fields) =>
        Error.Conflict("Championships.FieldsLocked", "These fields cannot be changed any more.").WithDetail("fields", fields);

    public static Error Incomplete(IReadOnlyList<string> fields) =>
        Error.Problem("Championships.Incomplete", "The form is not complete.").WithDetail("fields", fields);

    public static Error FormInvalid(IReadOnlyList<string> fields) =>
        Error.Problem("Championships.FormInvalid", "These fields do not fit.").WithDetail("fields", fields);

    public static Error RequirementsNotMet(IReadOnlyList<string> requirements) =>
        Error.Conflict("Championships.RequirementsNotMet", "The team does not meet the requirements.")
            .WithDetail("requirements", requirements);

    public static Error NotInTeam(IReadOnlyList<Guid> players) =>
        Error.Conflict("Championships.NotInTeam", "Players are not in the team.").WithDetail("players", players);

    public static Error PlayerTaken(IReadOnlyList<Guid> players) =>
        Error.Conflict("Championships.PlayerTaken", "Players are in another squad.").WithDetail("players", players);

    public static Error NotEnoughTeams(int needed) =>
        Error.Conflict("Championships.NotEnoughTeams", "There are not enough teams.").WithDetail("needed", needed);
}
