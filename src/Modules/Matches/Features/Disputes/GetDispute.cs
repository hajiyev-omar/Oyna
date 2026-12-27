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

namespace Matches.Features.Disputes;

/// <summary>GET /disputes/{id} (M-26c, M-26d), only for its two parties.</summary>
internal static class GetDispute
{
    internal sealed record Query(Guid UserId, Guid DisputeId) : IQuery<DisputeView>;

    internal sealed class Handler(ResultStore results, MatchesDbContext db, IPlayersQueries players) : IQueryHandler<Query, DisputeView>
    {
        public async Task<Result<DisputeView>> Handle(Query query, CancellationToken cancellationToken) =>
            await results.ReadDisputeAsync(query.DisputeId, cancellationToken) is var (sheet, dispute) && dispute.IsParty(query.UserId)
                ? await DisputeView.LoadAsync(sheet, dispute, db, players, query.UserId, cancellationToken)
                : MatchesErrors.DisputeNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(DisputeRoutes.One, async (
                    Guid id, IUserContext user, IQueryHandler<Query, DisputeView> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForParties()
                .Produces<DisputeView>();
    }
}
