using Common.Endpoints;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Identity.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features;

/// <summary>POST /auth/logout: revokes every token of this sign-in. Always 204, also for an unknown token.</summary>
internal static class Logout
{
    internal sealed record Command(string? Token) : ICommand;

    internal sealed class Handler(IdentityDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(command.Token))
            {
                return Result.Success();
            }

            var hash = Secrets.HashRefreshToken(command.Token);
            var family = await db.RefreshTokens.AsNoTracking()
                .Where(t => t.TokenHash == hash)
                .Select(t => new { t.FamilyId, t.UserId })
                .SingleOrDefaultAsync(cancellationToken);
            if (family is not null)
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await UserLock.ByIdAsync(db, family.UserId, cancellationToken);   // same order as an admin's block
                var now = clock.GetUtcNow();
                await db.RefreshTokens
                    .Where(t => t.FamilyId == family.FamilyId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("auth/logout", async (
                    RefreshSession.TokenRequest? request,
                    HttpContext http,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var web = string.IsNullOrEmpty(request?.RefreshToken);
                    if (web && !AuthHttp.HasCsrfHeader(http.Request))
                    {
                        return CustomResults.Problem(Result.Failure(IdentityErrors.MissingCsrfHeader));
                    }

                    var token = web ? http.Request.Cookies[AuthHttp.CookieName] : request!.RefreshToken;
                    var result = await handler.Handle(new Command(token), cancellationToken);
                    if (web)
                    {
                        AuthHttp.ClearCookie(http);
                    }

                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .WithTags("Auth")
                .AllowAnonymous()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
