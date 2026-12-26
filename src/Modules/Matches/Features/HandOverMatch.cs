using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features;

/// <summary>PUT /matches/{id}/captain (M-28c). With <c>leave</c> both happen or neither does.</summary>
internal static class HandOverMatch
{
    internal sealed record Request(Guid PlayerId, bool Leave = false);

    internal sealed record Command(Guid UserId, Guid MatchId, Guid PlayerId, bool Leave) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.PlayerId).NotEmpty();
    }

    internal sealed class Handler(MatchStore store, TimeProvider clock) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ChangeAsync(command.MatchId, command.UserId, async lobby =>
                command.Leave && await store.HasEnteredAsync(lobby, command.UserId, cancellationToken)
                    ? MatchesErrors.AlreadyEntered
                    : HandOver(lobby, command, clock.GetUtcNow()), cancellationToken);

        private static Result HandOver(Lobby lobby, Command command, DateTimeOffset now)
        {
            // A repeat comes from the old captain, who is a usual player by now or has left.
            var isRepeat = lobby.Match.CaptainId == command.PlayerId && lobby.WasEverIn(command.UserId);
            if ((isRepeat ? lobby.CheckOpen(now) : lobby.CheckCaptain(command.UserId, now)) is { } refused)
            {
                return refused;
            }

            var handedOver = lobby.HandOver(command.PlayerId);
            return handedOver.IsSuccess && command.Leave ? lobby.Leave(command.UserId, now) : handedOver;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{MatchRoutes.One}/captain", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.PlayerId, request.Leave);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
