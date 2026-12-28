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
using Teams.Domain;

namespace Teams.Features;

/// <summary>POST /teams: the team with the caller as captain (M-30).</summary>
internal static class CreateTeam
{
    internal sealed record Request(
        [property: Description("New for every form, the same for a repeat")] Guid RequestId,
        string Name,
        [property: Description("A district of Baku, e.g. Yasamal")] string District,
        [property: AllowedValues("5x5", "6x6", "7x7")] string Format,
        [property: AllowedValues("ByInvitation", "ByRequest", "Everyone")] string JoinPolicy);

    internal sealed record Command(Guid UserId, Guid RequestId, string Name, string District, string Format, string JoinPolicy)
        : ICommand<Response>, ITeamForm;

    internal sealed record Response(bool Created, TeamView Team);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            Include(new TeamFormRules());
            RuleFor(c => c.RequestId).NotEmpty();
        }
    }

    internal sealed class Handler(
        TeamsDbContext db, IPlayersQueries players, IOptions<TeamsOptions> options, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var details = ((ITeamForm)command).ToDetails();
            if (await ReplayAsync(command, details, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return TeamsErrors.ProfileNotFound;
            }

            var (team, captain, start) = Team.Create(
                Guid.NewGuid(), command.UserId, command.RequestId, details, options.Value.StartRating, clock.GetUtcNow());
            db.Teams.Add(team);
            db.Members.Add(captain);
            db.RatingChanges.Add(start);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                // A parallel repeat breaks the name or the request index, whichever is checked first: look for the request.
                return await ReplayAsync(command, details, cancellationToken) ?? TeamsErrors.NameTaken;
            }

            return new Response(Created: true, await ViewAsync(team.Id, command.UserId, cancellationToken));
        }

        /// <summary>Null when this request has not created a team.</summary>
        private async Task<Result<Response>?> ReplayAsync(Command command, TeamDetails details, CancellationToken cancellationToken)
        {
            var saved = await db.Teams.AsNoTracking()
                .Where(t => t.CreatedBy == command.UserId && t.RequestId == command.RequestId)
                .Select(t => new { t.Id, t.RequestHash })
                .SingleOrDefaultAsync(cancellationToken);
            if (saved is null)
            {
                return null;
            }

            return saved.RequestHash.AsSpan().SequenceEqual(details.Hash())
                ? new Response(Created: false, await ViewAsync(saved.Id, command.UserId, cancellationToken))
                : TeamsErrors.RequestIdReused;
        }

        private async Task<TeamView> ViewAsync(Guid teamId, Guid userId, CancellationToken cancellationToken) =>
            (await TeamView.LoadAsync(db, players, teamId, userId, options.Value.NewMatches, cancellationToken))!;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(TeamRoutes.Teams, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, request.RequestId, request.Name, request.District, request.Format, request.JoinPolicy);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{TeamRoutes.Teams}/{r.Team.Id}", r.Team) : Results.Ok(r.Team),
                        CustomResults.Problem);
                })
                .ForTeams()
                .RequireRateLimiting(RateLimitPolicies.TeamRequests)
                .Produces<TeamView>()
                .Produces<TeamView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
