using Common.Text;
using SharedKernel;

namespace Players.Domain;

/// <summary>Codes are part of docs/api/players.yaml: change them there first.</summary>
internal static class PlayersErrors
{
    public static readonly Error ProfileNotFound = Error.NotFound("Players.ProfileNotFound", "You have no profile yet.");

    public static readonly Error ProfileExists = Error.Conflict(
        "Players.ProfileExists", "There is a profile with other data. Change it with PUT.");

    public static readonly Error PlayerNotFound = Error.NotFound("Players.PlayerNotFound", "No such player.");

    public static readonly Error PhotoTooLarge = Error.Problem("Players.PhotoTooLarge", "The photo is over 10 MB.");

    public static readonly Error PhotoTypeNotAllowed = Error.Problem("Players.PhotoTypeNotAllowed", "The photo is JPG or PNG.");

    public static readonly Error PhotoLocked = Error.Conflict(
        "Players.PhotoLocked", "The photo cannot be replaced shortly before a match and during it.");

    public static readonly Error PhotoNotFound = Error.NotFound("Players.PhotoNotFound", "No photo.");

    public static readonly Error CannotBefriendSelf = Error.Conflict("Players.CannotBefriendSelf", "This is your own profile.");

    public static readonly Error RequestNotFound = Error.NotFound("Players.RequestNotFound", "No request from this player.");

    public static readonly Error AlreadyFriends = Error.Conflict("Players.AlreadyFriends", "The request was accepted before.");

    public static readonly Error InvalidCursor = Error.Validation(
        "Validation.Cursor", "Send nextCursor of the page before, unchanged.");

    public static readonly Error InvalidSearch = Error.Validation(
        "Validation.Search", $"The search is {PlayerName.MinLength} to {PlayerName.MaxLength} characters.");

    public static readonly Error InvalidDistrict = Error.Validation(
        "Validation.District", $"The district is one of: {string.Join(", ", Districts.All)}.");
}
