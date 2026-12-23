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

    public static readonly Error UserBlocked = Error.Forbidden("Identity.UserBlocked", "The account is blocked.");

    public static readonly Error UserNotFound = Error.Unauthorized("Identity.UserNotFound", "Sign in again.");
}
