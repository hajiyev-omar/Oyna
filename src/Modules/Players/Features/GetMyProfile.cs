using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>GET /players/me (M-36). 404 means that the client opens M-05.</summary>
internal static class GetMyProfile
{
    internal sealed record Query(Guid UserId) : IQuery<MyProfile>;

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options) : IQueryHandler<Query, MyProfile>
    {
        public async Task<Result<MyProfile>> Handle(Query query, CancellationToken cancellationToken) =>
            await MyProfile.LoadAsync(db, query.UserId, options.Value.NewMatches, cancellationToken) is { } profile
                ? profile
                : PlayersErrors.ProfileNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(PlayerRoutes.Me, async (
                    IUserContext user,
                    IQueryHandler<Query, MyProfile> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<MyProfile>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
