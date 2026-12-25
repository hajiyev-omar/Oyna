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

namespace Matches.Features.Joining;

/// <summary>POST /matches/{id}/requests/{playerId}/accept (M-22). Everything about the player is checked again: time has passed.</summary>
internal static class AcceptRequest
{
    internal sealed record Command(Guid UserId, Guid MatchId, Guid PlayerId) : ICommand;

    internal sealed class Handler(
        MatchesDbContext db, MatchStore store, Admission admission, IPlayersQueries players, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var player = await players.FindAsync(command.PlayerId, cancellationToken);
            return await store.ChangeAsync(command.MatchId, command.PlayerId, async lobby =>
            {
                if (lobby.CheckCaptain(command.UserId, clock.GetUtcNow()) is { } refused)
                {
                    return refused;
                }

                if (lobby.Find(command.PlayerId) is not null)
                {
                    return Result.Success();
                }

                var open = await db.OpenJoinAsync(command.MatchId, command.PlayerId, cancellationToken);
                if (player is null || open is not { Kind: JoinKind.Request, IsClosed: false })
                {
                    return lobby.IsFull ? MatchesErrors.MatchFull : MatchesErrors.RequestNotFound;
                }

                return player.IsNew && !lobby.HasPlaceForNew
                    ? MatchesErrors.TooManyNewPlayers
                    : await admission.AdmitAsync(
                        lobby, command.PlayerId, SeatSource.Request, player.IsNew, open, cancellationToken);
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/requests/{{playerId:guid}}/accept", async (
                    Guid id, Guid playerId, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, playerId), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
