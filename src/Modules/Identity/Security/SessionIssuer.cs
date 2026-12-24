using System.Globalization;
using System.Security.Claims;
using Common.Identity;
using Identity.Data;
using Identity.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Identity.Security;

/// <summary>A signed-in session as the client sees it. <see cref="RefreshToken"/> is plain text: it exists only here.</summary>
internal sealed record IssuedSession(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

/// <summary>Creates the access JWT and the next refresh token of a family. The caller saves and commits.</summary>
internal sealed class SessionIssuer(
    IdentityDbContext db,
    IOptions<JwtOptions> jwtOptions,
    IOptions<IdentityOptions> identityOptions)
{
    private static readonly JsonWebTokenHandler Handler = new();

    private readonly JwtOptions _jwt = jwtOptions.Value;
    private readonly IdentityOptions _identity = identityOptions.Value;

    public IssuedSession Issue(User user, IReadOnlyCollection<string> roles, Guid familyId, DateTimeOffset now)
    {
        var accessExpires = now + _jwt.AccessTokenLifetime;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("phone", user.Phone),
            new(JwtOptions.SessionVersionClaim, user.SessionVersion.ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer32),
        };
        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var accessToken = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = accessExpires.UtcDateTime,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(_jwt.KeyBytes()), SecurityAlgorithms.HmacSha256),
        });

        var refreshToken = Secrets.NewRefreshToken();
        var stored = Domain.RefreshToken.Issue(
            user.Id, familyId, Secrets.HashRefreshToken(refreshToken), now, _identity.RefreshTokenLifetime);
        db.RefreshTokens.Add(stored);

        return new IssuedSession(accessToken, accessExpires, refreshToken, stored.ExpiresAt);
    }
}
