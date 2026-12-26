using SharedKernel;

namespace Identity.Domain;

/// <summary>Codes are part of docs/api/auth.yaml: change them there first.</summary>
internal static class IdentityErrors
{
    public static readonly Error InvalidCode = Error.Problem("Identity.InvalidCode", "The code is wrong.");

    public static readonly Error CodeExpired = Error.Problem("Identity.CodeExpired", "Request a new code.");

    public static readonly Error TooManyAttempts = Error.TooManyRequests(
        "Identity.TooManyAttempts", "Too many wrong codes. Request a new code later.");

    public static readonly Error TooManyRequests = Error.TooManyRequests(
        "Identity.TooManyRequests", "Too many requests. Try again later.");

    public static readonly Error InvalidRefreshToken = Error.Unauthorized(
        "Identity.InvalidRefreshToken", "Sign in again.");

    public static readonly Error MissingCsrfHeader = Error.Problem(
        "Identity.MissingCsrfHeader", "Cookie requests must send X-Requested-With: oyna-web.");

    private static readonly Error Blocked = Error.Forbidden("Identity.UserBlocked", "The account is blocked.");

    /// <summary>The date and the reason are for the user: screen M-08b.</summary>
    public static Error UserBlocked(User user) =>
        Blocked.WithDetail("blockedUntil", user.BlockedUntil)
            .WithDetail("blockReason", user.BlockReason)
            .WithDetail("noShows", user.BlockNoShows);

    public static readonly Error UserNotFound = Error.Unauthorized("Identity.UserNotFound", "Sign in again.");

    // docs/api/admin-users.yaml

    public static readonly Error SearchTooBroad = Error.Problem(
        "Identity.SearchTooBroad", "Too many names match. Search by more letters.");

    public static readonly Error AccountNotFound = Error.NotFound("Identity.AccountNotFound", "No such user.");

    public static readonly Error NotAdmin = Error.Forbidden("Identity.NotAdmin", "Only an admin can do this.");

    public static readonly Error CannotBlockSelf = Error.Conflict(
        "Identity.CannotBlockSelf", "An admin cannot block their own account.");

    public static readonly Error LastAdmin = Error.Conflict("Identity.LastAdmin", "The last admin keeps the role.");

    public static readonly Error PlayerRoleRequired = Error.Conflict(
        "Identity.PlayerRoleRequired", "Every user keeps the role Player.");

    public static readonly Error PhoneTaken = Error.Conflict("Identity.PhoneTaken", "Another account uses this number.");
}
