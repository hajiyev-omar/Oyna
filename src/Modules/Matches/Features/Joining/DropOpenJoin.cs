using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features.Joining;

/// <summary>
/// The three ways to say no: the captain declines a request, the player takes it back, the player declines an invitation.
/// The row is deleted, so either side can start again. A repeat finds nothing and is fine.
/// </summary>
internal static class DropOpenJoin
{
    internal sealed record Command(Guid UserId, Guid MatchId, Guid PlayerId, JoinKind Kind) : ICommand;

    internal sealed class Handler(MatchesDbContext db, MatchStore store) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ChangeAsync(command.MatchId, playerId: null, async lobby =>
            {
                if (command.UserId != command.PlayerId && command.UserId != lobby.Match.CaptainId)
                {
                    return MatchesErrors.NotAllowed;
                }

                var open = await db.OpenJoinAsync(command.MatchId, command.PlayerId, cancellationToken);
                if (open?.Kind == command.Kind)
                {
                    db.OpenJoins.Remove(open);
                }

                return Result.Success();
            }, cancellationToken);
    }

    internal sealed class PlayerEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapDelete($"{MatchRoutes.One}/requests/mine", (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                    RunAsync(handler, new Command(user.UserId, id, user.UserId, JoinKind.Request), cancellationToken))
                .ForLobby()
                .Produces(StatusCodes.Status204NoContent);

            app.MapPost($"{MatchRoutes.One}/invitation/decline", (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                    RunAsync(handler, new Command(user.UserId, id, user.UserId, JoinKind.Invitation), cancellationToken))
                .ForLobby()
                .Produces(StatusCodes.Status204NoContent);
        }
    }

    internal sealed class CaptainEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/requests/{{playerId:guid}}/decline", (
                    Guid id, Guid playerId, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                    RunAsync(handler, new Command(user.UserId, id, playerId, JoinKind.Request), cancellationToken))
                .ForCaptain()
                .Produces(StatusCodes.Status204NoContent);
    }

    private static async Task<IResult> RunAsync(
        ICommandHandler<Command> handler, Command command, CancellationToken cancellationToken) =>
        (await handler.Handle(command, cancellationToken)).Match(Results.NoContent, CustomResults.Problem);
}
