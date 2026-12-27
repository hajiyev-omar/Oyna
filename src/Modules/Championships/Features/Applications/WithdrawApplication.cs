using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features.Applications;

/// <summary>POST /championships/{id}/applications/{applicationId}/withdraw: the captain takes back a waiting application.</summary>
internal static class WithdrawApplication
{
    internal sealed record Command(Guid UserId, Guid ChampionshipId, Guid ApplicationId) : ICommand;

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipStore store, ITeamsQueries teams) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (await db.FindApplicationAsync(command.ChampionshipId, command.ApplicationId, cancellationToken) is not { } found)
            {
                return ChampionshipsErrors.ApplicationNotFound;
            }

            // The captain of now: the one who applied can have handed the team over.
            if ((await teams.GetCardsAsync([found.TeamId], cancellationToken))[found.TeamId].CaptainId != command.UserId)
            {
                return ChampionshipsErrors.NotCaptain;
            }

            return await store.ChangeAsync(command.ChampionshipId, async (_, _) =>
            {
                var application = await db.Applications.Include(a => a.Squad)
                    .SingleAsync(a => a.Id == command.ApplicationId, cancellationToken);
                switch (application.Status)
                {
                    case ApplicationStatus.Withdrawn:
                        return Result.Success();
                    case ApplicationStatus.Waiting:
                        application.Withdraw();
                        return Result.Success();
                    default:
                        return ChampionshipsErrors.ApplicationDecided;
                }
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.One}/applications/{{applicationId:guid}}/withdraw", async (
                    Guid id, Guid applicationId, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, applicationId), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForPlayers()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
