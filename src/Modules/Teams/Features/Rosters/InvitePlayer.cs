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

/// <summary>POST /teams/{id}/invitations/{playerId}. Inviting a player who has already asked accepts their request.</summary>
internal static class InvitePlayer
{
    internal sealed record Command(Guid UserId, Guid TeamId, Guid PlayerId) : ICommand<MembershipResponse>;

    internal sealed class Handler(TeamsDbContext db, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, MembershipResponse>
    {
        public async Task<Result<MembershipResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            var playerExists = await players.HasProfileAsync(command.PlayerId, cancellationToken);
            var membership = Membership.Member;
            var result = await RosterStore.ChangeAsync(db, command.TeamId, async roster =>
            {
                if (!roster.CanManage(command.UserId))
                {
                    return TeamsErrors.NotAllowed;
                }

                if (!playerExists)
                {
                    return TeamsErrors.PlayerNotFound;
                }

                if (roster.Find(command.PlayerId) is not null)
                {
                    return Result.Success();
                }

                var open = await db.OpenJoinAsync(command.TeamId, command.PlayerId, cancellationToken);
                if (open?.Kind == JoinKind.Request)
                {
                    return db.Admit(roster, command.PlayerId, open, clock.GetUtcNow());
                }

                membership = Membership.Invited;
                if (open is not null)
                {
                    return Result.Success();
                }

                if (roster.IsFull)
                {
                    return TeamsErrors.TeamFull;
                }

                db.OpenJoins.Add(new OpenJoin
                {
                    TeamId = command.TeamId,
                    PlayerId = command.PlayerId,
                    Kind = JoinKind.Invitation,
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
            app.MapPost($"{TeamRoutes.One}/invitations/{{playerId:guid}}", async (
                    Guid id,
                    Guid playerId,
                    IUserContext user,
                    ICommandHandler<Command, MembershipResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, playerId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForRoster()
                .RequireRateLimiting(RateLimitPolicies.TeamRequests)
                .Produces<MembershipResponse>()
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
