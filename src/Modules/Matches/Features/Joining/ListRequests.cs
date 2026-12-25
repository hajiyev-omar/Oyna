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

namespace Matches.Features.Joining;

/// <summary>GET /matches/{id}/requests (M-22), oldest first. A new player has no rating here either.</summary>
internal static class ListRequests
{
    internal sealed record Item(Guid Id, string Name, string Position, int? Rating, bool IsNew, DateTimeOffset RequestedAt);

    internal sealed record Response(IReadOnlyList<Item> Items, int FreeSeats);

    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var match = await db.Matches.AsNoTracking()
                .Where(m => m.Id == query.MatchId)
                .Select(m => new
                {
                    m.CaptainId,
                    Free = m.Capacity - db.Seats.Count(s => s.MatchId == m.Id && s.Status == SeatStatus.Taken),
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (match is null)
            {
                return MatchesErrors.MatchNotFound;
            }

            if (match.CaptainId != query.UserId)
            {
                return MatchesErrors.NotAllowed;
            }

            var requests = await db.OpenJoins.AsNoTracking()
                .Where(j => j.MatchId == query.MatchId && j.Kind == JoinKind.Request && !j.IsClosed)
                .OrderBy(j => j.CreatedAt).ThenBy(j => j.PlayerId)
                .ToListAsync(cancellationToken);
            var summaries = await players.GetSummariesAsync([.. requests.Select(j => j.PlayerId)], cancellationToken);
            return new Response(
                [
                    .. requests.Select(j =>
                    {
                        var player = summaries[j.PlayerId];
                        return new Item(j.PlayerId, player.Name, player.Position, player.Rating, player.IsNew, j.CreatedAt);
                    }),
                ],
                match.Free);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{MatchRoutes.One}/requests", async (
                    Guid id, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<Response>();
    }
}
