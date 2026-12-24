using System.Text.Json.Serialization;
using Identity.Data;
using Identity.Domain;
using Identity.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Identity.Features;

internal sealed record UserDto(Guid Id, string Phone, IReadOnlyList<string> Roles);

/// <summary>What a handler returns on sign-in or refresh. The endpoint decides where the refresh token goes.</summary>
internal sealed record SignedIn(IssuedSession Session, UserDto User, bool IsNewUser, DateTimeOffset ServerTime);

/// <summary>The body of docs/api/auth.yaml <c>Session</c>.</summary>
internal sealed record SessionResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    DateTimeOffset ServerTime,
    UserDto User,
    bool IsNewUser);

/// <summary>
/// Web keeps the refresh token in an HttpOnly cookie scoped to the auth routes; mobile keeps it in the body.
/// Cookie calls must carry <c>X-Requested-With: oyna-web</c>: a cross-site form cannot set that header.
/// </summary>
internal static class AuthHttp
{
    public const string CookieName = "oyna_refresh";
    public const string CookiePath = "/api/v1/auth";
    public const string CsrfHeader = "X-Requested-With";
    public const string CsrfValue = "oyna-web";

    public static bool HasCsrfHeader(HttpRequest request) =>
        string.Equals(request.Headers[CsrfHeader], CsrfValue, StringComparison.Ordinal);

    public static IResult Session(HttpContext http, SignedIn signedIn, bool web)
    {
        if (web)
        {
            http.Response.Cookies.Append(CookieName, signedIn.Session.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = CookiePath,
                Expires = signedIn.Session.RefreshTokenExpiresAt,
                IsEssential = true,
            });
        }

        return Results.Ok(new SessionResponse(
            signedIn.Session.AccessToken,
            signedIn.Session.AccessTokenExpiresAt,
            web ? null : signedIn.Session.RefreshToken,
            signedIn.Session.RefreshTokenExpiresAt,
            signedIn.ServerTime,
            signedIn.User,
            signedIn.IsNewUser));
    }

    public static void ClearCookie(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
        });
}

/// <summary>Per-number bookkeeping of codes, always under the number's advisory lock.</summary>
internal static class OtpLedger
{
    /// <summary>Serialises everything that reads or changes the codes of one number, so every limit is exact.</summary>
    public static Task LockAsync(IdentityDbContext db, string phone, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtext({"otp:" + phone}))", cancellationToken);

    internal sealed record LastHour(int Codes, int Failures, DateTimeOffset? Oldest, DateTimeOffset? Newest);

    /// <summary>Codes sent and wrong guesses for this number in the last hour (a verified code's last attempt was right).</summary>
    public static async Task<LastHour> LastHourAsync(
        IdentityDbContext db, string phone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = now - TimeSpan.FromHours(1);
        var unlocked = await db.Users.AsNoTracking()
            .Where(u => u.Phone == phone)
            .Select(u => u.LoginUnlockedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (unlocked > since)
        {
            since = unlocked.Value;
        }

        var codes = await db.OtpCodes
            .AsNoTracking()
            .Where(c => c.Phone == phone && c.CreatedAt > since)
            .Select(c => new { c.Attempts, Verified = c.VerifiedAt != null, c.CreatedAt })
            .ToListAsync(cancellationToken);

        return new LastHour(
            codes.Count,
            codes.Sum(c => c.Verified ? c.Attempts - 1 : c.Attempts),
            codes.Count == 0 ? null : codes.Min(c => c.CreatedAt),
            codes.Count == 0 ? null : codes.Max(c => c.CreatedAt));
    }

    /// <summary>The hourly window frees up when its oldest code turns one hour old.</summary>
    public static TimeSpan UntilWindowFrees(LastHour window, DateTimeOffset now) =>
        window.Oldest is { } oldest ? oldest + TimeSpan.FromHours(1) - now : TimeSpan.FromHours(1);
}

/// <summary>
/// Row lock on a user, taken before the user's tokens are read or written: sign-in and refresh cannot slip a new session
/// past a block that is being saved. Lock order everywhere: admin lock, number (OtpLedger), user row, tokens.
/// </summary>
internal static class UserLock
{
    public static async Task<User?> ByIdAsync(IdentityDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await db.Users.FromSql($"SELECT *, xmin FROM identity.users WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();

    public static async Task<User?> ByPhoneAsync(IdentityDbContext db, string phone, CancellationToken cancellationToken) =>
        (await db.Users.FromSql($"SELECT *, xmin FROM identity.users WHERE phone = {phone} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
}

/// <summary>Changes of roles and blocks run one at a time.</summary>
internal static class AdminLock
{
    public static Task TakeAsync(IdentityDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('identity:admin'))", cancellationToken);
}

internal static class UserRoles
{
    public static Task<List<string>> OfAsync(IdentityDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.UserRoles.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderBy(r => r.Role)
            .Select(r => r.Role)
            .ToListAsync(cancellationToken);
}
