using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features.Applications;

/// <summary>GET /championships/{id}/teams/{teamId}/players: whom the captain can choose on M-44.</summary>
internal static class GetSquadChoice
{
    /// <param name="IsTaken">"Başqa komandada".</param>
    internal sealed record Choice(Guid Id, string Name, string Position, int? Rating, bool IsNew, bool IsTaken)
        : PlayerView(Id, Name, Position, Rating, IsNew);

    internal sealed record Response(int SquadSize, IReadOnlyList<Choice> Players);

    internal sealed record Query(Guid UserId, Guid ChampionshipId, Guid TeamId) : IQuery<Response>;

    internal sealed class Handler(ChampionshipsDbContext db, ITeamsQueries teams, IPlayersQueries players) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.PublishedAsync(query.ChampionshipId, cancellationToken) is not { } championship)
            {
                return ChampionshipsErrors.NotFound;
            }

            var team = (await teams.GetCardsAsync([query.TeamId], cancellationToken)).GetValueOrDefault(query.TeamId);
            if (team?.CaptainId != query.UserId)
            {
                return ChampionshipsErrors.NotCaptain;
            }

            var taken = (await db.EntriesAsync([championship.Id], [team], cancellationToken)).TakenFrom(championship.Id, team);
            var summaries = await players.GetSummariesAsync(team.Players, cancellationToken);
            return new Response(championship.SquadSize!.Value, [.. team.Players.Select(Of)]);

            Choice Of(Guid id)
            {
                var player = summaries[id];
                return new Choice(id, player.Name, player.Position, player.Rating, player.IsNew, taken.Contains(id));
            }
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChampionshipRoutes.One}/teams/{{teamId:guid}}/players", async (
                    Guid id,
                    Guid teamId,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id, teamId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
