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

/// <summary>POST /matches/{id}/cancel (M-28d). The event frees the slot (T9).</summary>
internal static class CancelMatch
{
    internal sealed record Command(Guid UserId, Guid MatchId) : ICommand;

    internal sealed class Handler(MatchStore store, TimeProvider clock) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ChangeAsync(command.MatchId, playerId: null, async lobby =>
            {
                var now = clock.GetUtcNow();
                if (lobby.CheckCaptain(command.UserId, now) is { } refused)
                {
                    var isRepeat = lobby.Match.CaptainId == command.UserId && lobby.Match.CancelReason is CancelReason.ByCaptain or CancelReason.NotGathered;
                    return isRepeat ? Result.Success() : refused;
                }

                if (!lobby.CanBeCancelled(now))
                {
                    return MatchesErrors.TooLateToCancel;
                }

                return await store.TryCancelAsync(lobby, CancelReason.ByCaptain, now, cancellationToken)
                    ? Result.Success()
                    : MatchesErrors.NotActive;
            }, cancellationToken, mayCancel: true);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/cancel", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
