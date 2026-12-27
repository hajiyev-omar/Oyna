using SharedKernel;

namespace Community.Domain;

/// <summary>Codes are part of docs/api/community.yaml: change them there first.</summary>
internal static class CommunityErrors
{
    public static readonly Error TopicNotFound = Error.NotFound("Community.TopicNotFound", "No such topic.");

    public static readonly Error MessageNotFound = Error.NotFound("Community.MessageNotFound", "No such message.");

    public static readonly Error ProfileNotFound = Error.NotFound("Community.ProfileNotFound", "You have no player profile yet.");

    public static readonly Error ComplexNotFound = Error.Problem("Community.ComplexNotFound", "No such complex.");

    public static readonly Error NotPlayedThere = Error.Forbidden(
        "Community.NotPlayedThere", "Only a player who has played there can write a review.");

    public static readonly Error TopicHidden = Error.Conflict("Community.TopicHidden", "The topic is hidden.");

    public static readonly Error MessageHidden = Error.Conflict("Community.MessageHidden", "The message is hidden.");

    public static readonly Error AlreadyComplained = Error.Conflict(
        "Community.AlreadyComplained", "You have complained about this message already.");

    public static readonly Error OwnMessage = Error.Conflict("Community.OwnMessage", "This is your own message.");

    public static readonly Error OfficialMessage = Error.Conflict("Community.OfficialMessage", "This message is by the platform.");

    public static readonly Error OwnCase = Error.Forbidden("Community.OwnCase", "Another admin has to decide this.");

    public static readonly Error NothingToDecide = Error.Conflict("Community.NothingToDecide", "There are no open complaints.");

    public static readonly Error NotHidden = Error.Conflict("Community.NotHidden", "The message is not hidden.");

    public static readonly Error NotBanned = Error.Conflict("Community.NotBanned", "The player has no writing ban.");

    public static readonly Error TooManyPinned = Error.Conflict(
        "Community.TooManyPinned", $"A section has at most {ForumRules.MaxPinned} pinned topics.");

    public static readonly Error RequestIdReused = Error.Conflict(
        "Community.RequestIdReused", "This requestId was used with other data.");

    public static readonly Error InvalidCursor = Error.Validation(
        "Validation.Cursor", "Send nextCursor of the page before, unchanged.");

    public static Error WritingBanned(DateTimeOffset until) =>
        Error.Forbidden("Community.WritingBanned", "You cannot write until then.").WithDetail("until", until);

    public static Error DailyLimit(int limit, TimeSpan retryAfter) =>
        Error.TooManyRequests("Community.DailyLimit", "Too many in 24 hours.").WithDetail("limit", limit).WithRetryAfter(retryAfter);
}
