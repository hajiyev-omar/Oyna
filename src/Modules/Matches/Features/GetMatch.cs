using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features;

/// <summary>GET /matches/{id}: open matches for everyone, a closed one only for its players and the invited.</summary>
internal static class GetMatch
{
    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<MatchView>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, MatchView>
    {
        public async Task<Result<MatchView>> Handle(Query query, CancellationToken cancellationToken)
        {
            var view = await MatchView.LoadAsync(db, players, query.MatchId, query.UserId, clock.GetUtcNow(), cancellationToken);
            return view is null ? MatchesErrors.MatchNotFound : view;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(MatchRoutes.One, async (
                    Guid id, IUserContext user, IQueryHandler<Query, MatchView> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForMatches()
                .Produces<MatchView>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
