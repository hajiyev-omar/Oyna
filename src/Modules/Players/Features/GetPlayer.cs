using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>GET /players/{id}: the card of M-09.</summary>
internal static class GetPlayer
{
    internal sealed record Query(Guid UserId, Guid PlayerId) : IQuery<PlayerCard>;

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options) : IQueryHandler<Query, PlayerCard>
    {
        public async Task<Result<PlayerCard>> Handle(Query query, CancellationToken cancellationToken)
        {
            var player = await db.Players.AsNoTracking().SingleOrDefaultAsync(p => p.Id == query.PlayerId, cancellationToken);
            if (player is null)
            {
                return PlayersErrors.PlayerNotFound;
            }

            var friendship = query.UserId == query.PlayerId
                ? FriendshipView.Self
                : (await db.Friendships.AsNoTracking().Between(query.UserId, query.PlayerId)
                    .SingleOrDefaultAsync(cancellationToken))?.SeenBy(query.UserId) ?? FriendshipView.None;
            return PlayerCard.Of(player, friendship, options.Value.NewMatches);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{PlayerRoutes.Players}/{{id:guid}}", async (
                    Guid id,
                    IUserContext user,
                    IQueryHandler<Query, PlayerCard> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<PlayerCard>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
