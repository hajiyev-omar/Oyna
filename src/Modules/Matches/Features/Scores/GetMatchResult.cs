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

namespace Matches.Features.Scores;

/// <summary>GET /matches/{id}/result (M-26), only for players who had a place at the end.</summary>
internal static class GetMatchResult
{
    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<ResultView>;

    internal sealed class Handler(ResultStore results, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, ResultView>
    {
        public async Task<Result<ResultView>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            if (await results.ReadAsync(query.MatchId, cancellationToken) is not { } sheet || !sheet.Lobby.WasEverIn(query.UserId))
            {
                return MatchesErrors.MatchNotFound;
            }

            // Before the look at the place: a cancelled match has no players any more.
            return ResultSheet.CheckOver(sheet.Match, now) is { } notOver ? notOver
                : sheet.Lobby.Find(query.UserId) is null ? MatchesErrors.MatchNotFound
                : await ResultView.LoadAsync(sheet, players, query.UserId, now, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{MatchRoutes.One}/result", async (
                    Guid id, IUserContext user, IQueryHandler<Query, ResultView> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForResults()
                .Produces<ResultView>()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
