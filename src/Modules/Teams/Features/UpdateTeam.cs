using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Contracts;
using SharedKernel;
using Teams.Data;
using Teams.Data.Configurations;
using Teams.Domain;

namespace Teams.Features;

/// <summary>PUT /teams/{id}: the captain changes the form of M-30.</summary>
internal static class UpdateTeam
{
    internal sealed record Request(
        string Name,
        [property: Description("A district of Baku, e.g. Yasamal")] string District,
        [property: AllowedValues("5x5", "6x6", "7x7")] string Format,
        [property: AllowedValues("ByInvitation", "ByRequest", "Everyone")] string JoinPolicy);

    internal sealed record Command(Guid UserId, Guid TeamId, string Name, string District, string Format, string JoinPolicy)
        : ICommand<TeamView>, ITeamForm;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => Include(new TeamFormRules());
    }

    internal sealed class Handler(TeamsDbContext db, IPlayersQueries players, IOptions<TeamsOptions> options)
        : ICommandHandler<Command, TeamView>
    {
        public async Task<Result<TeamView>> Handle(Command command, CancellationToken cancellationToken)
        {
            try
            {
                var changed = await RosterStore.ChangeAsync(db, command.TeamId, roster =>
                {
                    if (!roster.IsCaptain(command.UserId))
                    {
                        return Task.FromResult<Result>(TeamsErrors.NotAllowed);
                    }

                    roster.Team.Update(((ITeamForm)command).ToDetails());
                    return Task.FromResult(Result.Success());
                }, cancellationToken);
                if (changed.IsFailure)
                {
                    return changed.Error;
                }
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(TeamConfiguration.UniqueName))
            {
                return TeamsErrors.NameTaken;
            }

            return (await TeamView.LoadAsync(
                db, players, command.TeamId, command.UserId, options.Value.NewMatches, cancellationToken))!;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(TeamRoutes.One, async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, TeamView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.Name, request.District, request.Format, request.JoinPolicy);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForTeams()
                .Produces<TeamView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
