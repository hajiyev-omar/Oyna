using SharedKernel;

namespace Matches.Domain;

/// <summary>Codes are part of docs/api/matches.yaml and results.yaml: change them there first.</summary>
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

    public static readonly Error NotAllowed = Error.Forbidden("Matches.NotAllowed", "You are not the captain of this match.");

    public static readonly Error NotInMatch = Error.Forbidden("Matches.NotAllowed", "You are not in this match.");

    public static readonly Error InvitationNeeded = Error.Conflict("Matches.InvitationNeeded", "Only the captain can invite you.");

    public static readonly Error RatingOutOfRange = Error.Conflict(
        "Matches.RatingOutOfRange", "Your rating is outside the range of this match.");

    public static readonly Error TooManyNewPlayers = Error.Conflict(
        "Matches.TooManyNewPlayers", $"The match already has {Lobby.MaxNewFromList} new players from the list.");

    public static readonly Error TooManyActiveMatches = Error.Conflict(
        "Matches.TooManyActiveMatches", "The player has too many matches ahead.");

    public static readonly Error TimeOverlap = Error.Conflict("Matches.TimeOverlap", "The player has a match at this time.");

    public static readonly Error RequestNotFound = Error.NotFound("Matches.RequestNotFound", "No request from this player.");

    public static readonly Error InviteNotFound = Error.NotFound("Matches.InviteNotFound", "No match with this code.");

    public static readonly Error NotAFriend = Error.Conflict("Matches.NotAFriend", "Not all of these players are your friends.");

    public static readonly Error TeamNotAllowed = Error.Forbidden("Matches.TeamNotAllowed", "You do not manage such a team.");

    public static readonly Error CaptainCannotLeave = Error.Conflict(
        "Matches.CaptainCannotLeave", "Hand the match over or cancel it.");

    public static readonly Error IsCaptain = Error.Conflict("Matches.IsCaptain", "The captain cannot be removed.");

    public static readonly Error PlayerBlocked = Error.Conflict(
        "Matches.PlayerBlocked", "The player is blocked when the match starts.");

    public static readonly Error AlreadyEntered = Error.Conflict(
        "Matches.AlreadyEntered", "The player has entered the field and stays in the match.");

    public static readonly Error PlayerNotInMatch = Error.NotFound("Matches.PlayerNotInMatch", "This player is not in the match.");

    public static readonly Error TooLateToCancel = Error.Conflict(
        "Matches.TooLateToCancel", "The match was full after the free time. Hand it over instead.");

    public static readonly Error NotGathered = Error.Conflict(
        "Matches.NotGathered", "The sides are made when the match is full or its deadline is over.");

    public static readonly Error InvalidSplit = Error.Validation(
        "Matches.InvalidSplit",
        "Everybody in the match once, the captain on side A, captainB on side B, at most one player more on one side.");

    public static readonly Error NotOver = Error.Conflict("Matches.NotOver", "The match is not over yet.");

    public static readonly Error NoSides = Error.Conflict("Matches.NoSides", "The captain has not confirmed the sides.");

    public static readonly Error NobodyEntered = Error.Conflict("Matches.NobodyEntered", "Nobody has entered the field yet.");

    public static readonly Error NotScorer = Error.Forbidden("Matches.NotScorer", "Another player sends the score of your side.");

    public static readonly Error ScoreAlreadySent = Error.Conflict(
        "Matches.ScoreAlreadySent", "Your side has sent another score. It cannot be changed.");

    public static readonly Error ScoreClosed = Error.Conflict("Matches.ScoreClosed", "The time to send a score is over.");

    public static readonly Error InvalidCursor = Error.Validation(
        "Validation.Cursor", "Send nextCursor of the page before, unchanged.");
}
