using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features;

/// <summary>POST /matches/{id}/split/suggestion (M-23, "Yenidən böl"). Nothing is saved.</summary>
internal static class SuggestSplit
{
    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<SplitView>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players, Random random, TimeProvider clock)
        : IQueryHandler<Query, SplitView>
    {
        public async Task<Result<SplitView>> Handle(Query query, CancellationToken cancellationToken)
        {
            var match = await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.Id == query.MatchId, cancellationToken);
            if (match is null)
            {
                return MatchesErrors.MatchNotFound;
            }

            var seats = await db.Seats.AsNoTracking().Where(s => s.MatchId == match.Id).ToListAsync(cancellationToken);
            var lobby = new Lobby(match, seats);
            if (lobby.CheckSplit(query.UserId, clock.GetUtcNow()) is { } refused)
            {
                return refused;
            }

            var ids = lobby.Taken.Select(s => s.PlayerId).ToList();
            var summaries = await players.GetSummariesAsync(ids, cancellationToken);
            var sides = SplitPlanner.Suggest([.. ids.Select(id => new SplitPlayer(id, summaries[id].Rating))], match.CaptainId, random);
            var captainB = sides.B.OrderByDescending(id => summaries[id].Rating ?? 0).Select(id => (Guid?)id).FirstOrDefault();
            return SplitView.Of(sides, match.CaptainId, captainB, summaries);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/split/suggestion", async (
                    Guid id, IUserContext user, IQueryHandler<Query, SplitView> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<SplitView>()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
