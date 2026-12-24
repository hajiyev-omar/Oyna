using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features.Rosters;

/// <summary>
/// Accept and decline: the player answers an invitation, the captain or a deputy answers a request. Nobody can answer
/// for the other side.
/// </summary>
internal static class AnswerJoin
{
    internal sealed record Command(Guid UserId, Guid TeamId, Guid PlayerId, JoinKind Kind, bool Accept) : ICommand;

    internal sealed class Handler(TeamsDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await RosterStore.ChangeAsync(db, command.TeamId, async roster =>
            {
                var allowed = command.Kind == JoinKind.Request
                    ? roster.CanManage(command.UserId)
                    : command.UserId == command.PlayerId;
                if (!allowed)
                {
                    return TeamsErrors.NotAllowed;
                }

                if (roster.Find(command.PlayerId) is not null)
                {
                    return command.Accept ? Result.Success() : TeamsErrors.AlreadyMember;
                }

                var open = await db.OpenJoinAsync(command.TeamId, command.PlayerId, cancellationToken);
                if (open?.Kind != command.Kind)
                {
                    return !command.Accept ? Result.Success()
                        : command.Kind == JoinKind.Request ? TeamsErrors.RequestNotFound
                        : TeamsErrors.InvitationNotFound;
                }

                if (command.Accept)
                {
                    return db.Admit(roster, command.PlayerId, open, clock.GetUtcNow());
                }

                db.OpenJoins.Remove(open);
                return Result.Success();
            }, cancellationToken);
    }

    internal sealed class InvitationEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            Map(app, "accept", accept: true);
            Map(app, "decline", accept: false);
        }

        private static void Map(IEndpointRouteBuilder app, string action, bool accept) =>
            app.MapPost($"{TeamRoutes.One}/invitation/{action}", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, user.UserId, JoinKind.Invitation, accept);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }

    internal sealed class RequestEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            Map(app, "accept", accept: true);
            Map(app, "decline", accept: false);
        }

        private static void Map(IEndpointRouteBuilder app, string action, bool accept) =>
            app.MapPost($"{TeamRoutes.One}/requests/{{playerId:guid}}/{action}", async (
                    Guid id,
                    Guid playerId,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, playerId, JoinKind.Request, accept);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
