using Common.Endpoints;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Identity.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Identity.Features;

/// <summary>POST /auth/refresh: rotates the refresh token. A used token presented again revokes its whole family.</summary>
internal static partial class RefreshSession
{
    /// <summary>Mobile sends the token; web sends nothing and relies on the cookie.</summary>
    internal sealed record TokenRequest(string? RefreshToken);

    internal sealed record Command(string Token) : ICommand<SignedIn>;

    internal sealed partial class Handler(
        IdentityDbContext db,
        SessionIssuer sessions,
        TimeProvider clock,
        ILogger<Handler> logger) : ICommandHandler<Command, SignedIn>
    {
        public async Task<Result<SignedIn>> Handle(Command command, CancellationToken cancellationToken)
        {
            var hash = Secrets.HashRefreshToken(command.Token);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var now = clock.GetUtcNow();

            // The conditional update is the rotation: of two parallel calls with one token, exactly one sees 1 row.
            // The other waits for the winner's row lock, then sees used_at set and goes down the reuse path below.
            var claimed = await db.RefreshTokens
                .Where(t => t.TokenHash == hash && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

            var token = await db.RefreshTokens.AsNoTracking()
                .Where(t => t.TokenHash == hash)
                .Select(t => new { t.UserId, t.FamilyId, t.UsedAt, t.RevokedAt })
                .SingleOrDefaultAsync(cancellationToken);

            if (claimed == 0)
            {
                if (token is { RevokedAt: null, UsedAt: not null })
                {
                    await RevokeFamilyAsync(token.FamilyId, now, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    LogReuse(logger, token.UserId, token.FamilyId);
                }

                return IdentityErrors.InvalidRefreshToken;
            }

            var user = await db.Users.AsNoTracking()
                .Where(u => u.Id == token!.UserId)
                .Select(u => new { u.Id, u.Phone, u.Status })
                .SingleAsync(cancellationToken);
            if (user.Status == UserStatus.Blocked)
            {
                await RevokeFamilyAsync(token!.FamilyId, now, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return IdentityErrors.UserBlocked;
            }

            var roles = await UserRoles.OfAsync(db, user.Id, cancellationToken);
            var session = sessions.Issue(user.Id, user.Phone, roles, token!.FamilyId, now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new SignedIn(session, new UserDto(user.Id, user.Phone, roles), IsNewUser: false, now);
        }

        private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
            db.RefreshTokens
                .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

        [LoggerMessage(Level = LogLevel.Warning,
            Message = "Refresh token reuse: family {FamilyId} of user {UserId} revoked")]
        private static partial void LogReuse(ILogger logger, Guid userId, Guid familyId);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("auth/refresh", async (
                    TokenRequest? request,
                    HttpContext http,
                    ICommandHandler<Command, SignedIn> handler,
                    CancellationToken cancellationToken) =>
                {
                    var web = string.IsNullOrEmpty(request?.RefreshToken);
                    if (web && !AuthHttp.HasCsrfHeader(http.Request))
                    {
                        return CustomResults.Problem(Result.Failure(IdentityErrors.MissingCsrfHeader));
                    }

                    var token = web ? http.Request.Cookies[AuthHttp.CookieName] : request!.RefreshToken;
                    if (string.IsNullOrEmpty(token))
                    {
                        return CustomResults.Problem(Result.Failure(IdentityErrors.InvalidRefreshToken));
                    }

                    var result = await handler.Handle(new Command(token), cancellationToken);
                    if (result.IsFailure && web)
                    {
                        AuthHttp.ClearCookie(http);
                    }

                    return result.Match(signedIn => AuthHttp.Session(http, signedIn, web), CustomResults.Problem);
                })
                .WithTags("Auth")
                .AllowAnonymous()
                .Produces<SessionResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
