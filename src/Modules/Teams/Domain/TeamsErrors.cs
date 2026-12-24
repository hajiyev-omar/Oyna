using Common.Text;
using SharedKernel;

namespace Teams.Domain;

/// <summary>Codes are part of docs/api/teams.yaml: change them there first.</summary>
internal static class TeamsErrors
{
    public static readonly Error ProfileNotFound = Error.NotFound("Teams.ProfileNotFound", "You have no player profile yet.");

    public static readonly Error TeamNotFound = Error.NotFound("Teams.TeamNotFound", "No such team.");

    public static readonly Error PlayerNotFound = Error.NotFound("Teams.PlayerNotFound", "No such player.");

    public static readonly Error MemberNotFound = Error.NotFound("Teams.MemberNotFound", "This player is not in the team.");

    public static readonly Error NotAllowed = Error.Forbidden("Teams.NotAllowed", "Your role in this team is not enough.");

    public static readonly Error NameTaken = Error.Conflict("Teams.NameTaken", "There is a team with this name.");

    public static readonly Error RequestIdReused = Error.Conflict(
        "Teams.RequestIdReused", "This requestId has created a team with other data.");

    public static readonly Error TeamFull = Error.Conflict("Teams.TeamFull", $"The team has {Roster.MaxMembers} players.");

    public static readonly Error InvitationOnly = Error.Conflict("Teams.InvitationOnly", "Players join this team by invitation.");

    public static readonly Error InvitationNotFound = Error.NotFound("Teams.InvitationNotFound", "This team has not invited you.");

    public static readonly Error RequestNotFound = Error.NotFound("Teams.RequestNotFound", "No request from this player.");

    public static readonly Error AlreadyMember = Error.Conflict("Teams.AlreadyMember", "The player is already in the team.");

    public static readonly Error CaptainCannotLeave = Error.Conflict(
        "Teams.CaptainCannotLeave", "Hand the captaincy over before leaving.");

    public static readonly Error IsCaptain = Error.Conflict(
        "Teams.IsCaptain", "This player is the captain. Hand the captaincy over first.");

    public static readonly Error LogoTooLarge = Error.Problem("Teams.LogoTooLarge", "The logo is over 10 MB.");

    public static readonly Error LogoTypeNotAllowed = Error.Problem("Teams.LogoTypeNotAllowed", "The logo is JPG or PNG.");

    public static readonly Error LogoNotSquare = Error.Problem("Teams.LogoNotSquare", "The logo is square.");

    public static readonly Error LogoTooSmall = Error.Problem(
        "Teams.LogoTooSmall", $"The logo is at least {Team.MinLogoPixels}×{Team.MinLogoPixels}.");

    public static readonly Error LogoNotFound = Error.NotFound("Teams.LogoNotFound", "No logo.");

    public static readonly Error InvalidCursor = Error.Validation(
        "Validation.Cursor", "Send nextCursor of the page before, unchanged.");

    public static readonly Error InvalidDistrict = Error.Validation(
        "Validation.District", $"The district is one of: {string.Join(", ", Districts.All)}.");
}
