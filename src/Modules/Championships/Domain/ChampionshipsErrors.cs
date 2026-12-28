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

    public static readonly Error GameNotFound = Error.NotFound("Championships.GameNotFound", "No such game.");

    public static readonly Error FieldNotSuitable = Error.Problem(
        "Championships.FieldNotSuitable", "The field is in another complex, has another format or is hidden.");

    public static readonly Error OutsideOpeningHours = Error.Problem("Championships.OutsideOpeningHours", "The field is closed then.");

    public static readonly Error InvalidStart = Error.Problem(
        "Championships.InvalidStart", "A game starts in the future, at :00 or :30.");

    public static readonly Error OutsideDays = Error.Problem("Championships.OutsideDays", "This is not a day of the championship.");

    public static readonly Error TooFarAhead = Error.Problem("Championships.TooFarAhead", "This day is too far ahead.");

    public static readonly Error SlotTaken = Error.Conflict("Championships.SlotTaken", "The hour is taken.");

    public static readonly Error SlotPending = Error.Conflict("Championships.SlotPending", "The last change of the time is not done yet.");

    public static readonly Error HasResult = Error.Conflict("Championships.HasResult", "The game has a result.");

    public static readonly Error PenaltiesNeeded = Error.Problem(
        "Championships.PenaltiesNeeded", "A draw in the play-off needs penalties with a winner.");

    public static readonly Error PenaltiesNotAllowed = Error.Problem(
        "Championships.PenaltiesNotAllowed", "Penalties are only for a draw in the play-off.");

    public static readonly Error LoserNotHere = Error.Validation("Validation.LoserTeamId", "The loser is one of the two teams.");

    public static readonly Error ResultConflict = Error.Conflict("Championships.ResultConflict", "The result was changed meanwhile.");

    public static readonly Error GameNotStarted = Error.Conflict("Championships.GameNotStarted", "The game has not started.");

    public static readonly Error TeamsUnknown = Error.Conflict("Championships.TeamsUnknown", "The teams of the game are not known yet.");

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

    /// <param name="teams">Empty when only the database noticed it.</param>
    public static Error TeamBusy(IReadOnlyList<Guid> teams) =>
        Error.Conflict("Championships.TeamBusy", "A team plays another game then.").WithDetail("teams", teams);

    public static Error WrongOrder(IReadOnlyList<int> games) =>
        Error.Conflict("Championships.WrongOrder", "A play-off game starts when the games before it are over.").WithDetail("games", games);

    public static Error NextGamePlayed(IReadOnlyList<int> games) =>
        Error.Conflict("Championships.NextGamePlayed", "The next games have begun with the other team.").WithDetail("games", games);

    public static Error GamesOutside(IReadOnlyList<int> games) =>
        Error.Conflict("Championships.GamesOutside", "Games are planned outside these days.").WithDetail("games", games);

    public static Error GoalsNotFit(IReadOnlyList<Guid> players) =>
        Error.Problem("Championships.GoalsNotFit", "These goals do not fit the squads and the score.").WithDetail("players", players);

    public static Error NotEnoughTeams(int needed) =>
        Error.Conflict("Championships.NotEnoughTeams", "There are not enough teams.").WithDetail("needed", needed);
}
