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

/// <summary>PUT /teams/{id}/captain. The old captain becomes an ordinary player and can leave.</summary>
internal static class HandOverCaptaincy
{
    internal sealed record Request(Guid PlayerId);

    internal sealed record Command(Guid UserId, Guid TeamId, Guid PlayerId) : ICommand;

    internal sealed class Handler(TeamsDbContext db) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await RosterStore.ChangeAsync(db, command.TeamId, async roster =>
            {
                if (roster.Find(command.UserId) is not { } caller)
                {
                    return TeamsErrors.NotAllowed;
                }

                if (roster.IsCaptain(command.PlayerId))
                {
                    return Result.Success();   // a repeat, or the captain chose themselves
                }

                if (caller.Role != TeamRole.Captain)
                {
                    return TeamsErrors.NotAllowed;
                }

                if (roster.Find(command.PlayerId) is not { } next)
                {
                    return TeamsErrors.MemberNotFound;
                }

                // Two steps in one transaction: ux_members_one_captain refuses two captains even for a moment.
                caller.Role = TeamRole.Player;
                await db.SaveChangesAsync(cancellationToken);
                next.Role = TeamRole.Captain;
                return Result.Success();
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{TeamRoutes.One}/captain", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.PlayerId), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
