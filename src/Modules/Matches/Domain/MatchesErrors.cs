using SharedKernel;

namespace Matches.Domain;

/// <summary>Codes are part of docs/api/matches.yaml: change them there first.</summary>
internal static class MatchesErrors
{
    public static readonly Error ProfileNotFound = Error.NotFound("Matches.ProfileNotFound", "You have no player profile yet.");

    public static readonly Error MatchNotFound = Error.NotFound("Matches.MatchNotFound", "No such match.");

    public static readonly Error HoldNotFound = Error.NotFound("Matches.HoldNotFound", "You hold no such slot.");

    public static readonly Error HoldExpired = Error.Conflict("Matches.HoldExpired", "The slot is not held for you any more.");

    public static readonly Error AlreadyCreated = Error.Conflict("Matches.AlreadyCreated", "This slot already has a match.");

    public static readonly Error RequestIdReused = Error.Conflict(
        "Matches.RequestIdReused", "This requestId was used with other data.");

    public static readonly Error NotActive = Error.Conflict("Matches.NotActive", "The match is cancelled or finished.");

    public static readonly Error Started = Error.Conflict("Matches.Started", "The match has started.");

    public static readonly Error MatchFull = Error.Conflict("Matches.MatchFull", "All places are taken.");
}
