using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features;

/// <summary>GET /auth/me: the signed-in user, read from the database (a blocked user gets 403 at once).</summary>
internal static class GetMe
{
    internal sealed record Query(Guid UserId) : IQuery<UserDto>;

    internal sealed class Handler(IdentityDbContext db) : IQueryHandler<Query, UserDto>
    {
        public async Task<Result<UserDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Id == query.UserId)
                .Select(u => new { u.Id, u.Phone, u.Status })
                .SingleOrDefaultAsync(cancellationToken);
            if (user is null)
            {
                return IdentityErrors.UserNotFound;
            }

            if (user.Status == UserStatus.Blocked)
            {
                return IdentityErrors.UserBlocked;
            }

            return new UserDto(user.Id, user.Phone, await UserRoles.OfAsync(db, user.Id, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("auth/me", async (
                    IUserContext user,
                    IQueryHandler<Query, UserDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Auth")
                .RequireAuthorization()
                .Produces<UserDto>()
                .Produces(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
