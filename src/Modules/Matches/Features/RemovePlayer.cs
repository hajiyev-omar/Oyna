using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features;

/// <summary>DELETE /matches/{id}/seats/{playerId} ("Oyunçunu çıxar" of M-18c). Only a personal invitation brings the player back.</summary>
internal static class RemovePlayer
{
    internal sealed record Command(Guid UserId, Guid MatchId, Guid PlayerId) : ICommand;

    internal sealed class Handler(MatchStore store, TimeProvider clock) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ChangeAsync(command.MatchId, command.PlayerId, async lobby =>
            {
                var now = clock.GetUtcNow();
                return lobby.CheckCaptain(command.UserId, now) is { } refused ? refused
                    : await store.HasEnteredAsync(lobby, command.PlayerId, cancellationToken) ? MatchesErrors.AlreadyEntered
                    : lobby.Remove(command.PlayerId, now);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{MatchRoutes.One}/seats/{{playerId:guid}}", async (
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
