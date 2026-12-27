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

namespace Championships.Features.Admin;

/// <summary>POST /admin/championships/{id}/applications/{applicationId}/approve (A-13). Takes the first free place.</summary>
internal static class ApproveApplication
{
    internal sealed record Command(Guid AdminId, Guid ChampionshipId, Guid ApplicationId) : ICommand;

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipStore store, ITeamsQueries teams) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (await db.FindApplicationAsync(command.ChampionshipId, command.ApplicationId, cancellationToken) is not { } found)
            {
                return ChampionshipsErrors.ApplicationNotFound;
            }

            // The squad never changes, only the team does.
            var team = (await teams.GetCardsAsync([found.TeamId], cancellationToken))[found.TeamId];
            Guid[] left = [.. found.Squad.Select(p => p.PlayerId).Except(team.Players)];

            return await store.ChangeAsync(command.ChampionshipId, async (championship, now) =>
            {
                if (championship.CheckDecidable() is { } error)
                {
                    return error;
                }

                var application = await db.Applications.SingleAsync(a => a.Id == command.ApplicationId, cancellationToken);
                if (application.Status != ApplicationStatus.Waiting)
                {
                    return ChampionshipsErrors.ApplicationDecided;
                }

                var taken = await db.Applications.Where(a => a.ChampionshipId == championship.Id && a.Place != null)
                    .Select(a => a.Place!.Value).ToListAsync(cancellationToken);
                if (taken.Count >= championship.Places)
                {
                    return ChampionshipsErrors.Full;
                }

                if (left.Length > 0)
                {
                    return ChampionshipsErrors.NotInTeam(left);
                }

                application.Approve(command.AdminId, Enumerable.Range(1, championship.Places!.Value).Except(taken).First(), now);
                store.Log(command.AdminId, AdminActionType.ApplicationApproved, championship.Id, now, application.Id);
                return Result.Success();
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminApplication}/approve", async (
                    Guid id, Guid applicationId, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, applicationId), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
