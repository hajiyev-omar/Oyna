using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features.Rosters;

/// <summary>POST /teams/{id}/join: a place at once or a request, as the team wants. An invited player always joins.</summary>
internal static class JoinTeam
{
    internal sealed record Command(Guid UserId, Guid TeamId) : ICommand<MembershipResponse>;

    internal sealed class Handler(TeamsDbContext db, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, MembershipResponse>
    {
        public async Task<Result<MembershipResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return TeamsErrors.ProfileNotFound;
            }

            var membership = Membership.Member;
            var result = await RosterStore.ChangeAsync(db, command.TeamId, async roster =>
            {
                if (roster.Find(command.UserId) is not null)
                {
                    return Result.Success();
                }

                var policy = roster.Team.JoinPolicy;
                var open = await db.OpenJoinAsync(command.TeamId, command.UserId, cancellationToken);
                if (policy == JoinPolicy.Everyone || open?.Kind == JoinKind.Invitation)
                {
                    return db.Admit(roster, command.UserId, open, clock.GetUtcNow());
                }

                membership = Membership.RequestSent;
                if (open is not null)
                {
                    return Result.Success();
                }

                if (policy == JoinPolicy.ByInvitation)
                {
                    return TeamsErrors.InvitationOnly;
                }

                if (roster.IsFull)
                {
                    return TeamsErrors.TeamFull;
                }

                db.OpenJoins.Add(new OpenJoin
                {
                    TeamId = command.TeamId,
                    PlayerId = command.UserId,
                    Kind = JoinKind.Request,
                    CreatedBy = command.UserId,
                    CreatedAt = clock.GetUtcNow(),
                });
                return Result.Success();
            }, cancellationToken);

            return result.IsSuccess ? MembershipResponse.Of(membership) : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{TeamRoutes.One}/join", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command, MembershipResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForRoster()
                .RequireRateLimiting(RateLimitPolicies.TeamRequests)
                .Produces<MembershipResponse>()
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
