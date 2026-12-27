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

/// <summary>POST /admin/championships/{id}/groups (A-13). Once: a repeat answers with the same groups.</summary>
internal static class FormGroups
{
    internal sealed record Command(Guid AdminId, Guid Id) : ICommand<AdminChampionship>;

    internal sealed class Handler(
        ChampionshipsDbContext db, ChampionshipStore store, ChampionshipViews views, ITeamsQueries teams)
        : ICommandHandler<Command, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await store.ChangeAsync(command.Id, async (championship, now) =>
            {
                if (championship.GroupsFormedAt is not null)
                {
                    return Result.Success();
                }

                if (championship.Status != ChampionshipStatus.Closed)
                {
                    return championship.WrongStatus();
                }

                var active = await db.Applications
                    .Where(a => a.ChampionshipId == command.Id
                        && (a.Status == ApplicationStatus.Waiting || a.Status == ApplicationStatus.Approved))
                    .ToListAsync(cancellationToken);
                if (active.Any(a => a.Status == ApplicationStatus.Waiting))
                {
                    return ChampionshipsErrors.ApplicationsWaiting;
                }

                var cards = await teams.GetCardsAsync([.. active.Select(a => a.TeamId)], cancellationToken);
                var drawn = GroupPlan.Deal(
                    championship.PlaySystem!.Value,
                    championship.Places!.Value,
                    [.. active.Select(a => new RatedTeam(a.TeamId, cards[a.TeamId].RatingForOrder))]);
                if (drawn.IsFailure)
                {
                    return drawn;
                }

                foreach (var team in drawn.Value)
                {
                    active.Single(a => a.TeamId == team.Id).SetDraw(team, cards[team.Id].Rating);
                }

                championship.SetGroupsFormed(now);
                store.Log(command.AdminId, AdminActionType.GroupsFormed, championship.Id, now);
                return Result.Success();
            }, cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminAsync(command.Id, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminOne}/groups", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command, AdminChampionship> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdminActions();
    }
}
