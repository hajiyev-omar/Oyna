using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;
using Teams.Contracts;

namespace Matches.Features.Joining;

/// <summary>POST /matches/{id}/invitations (M-19): friends by name or a whole team. Nothing is reserved.</summary>
internal static class InvitePlayers
{
    private const int MaxPlayers = 50;

    internal sealed record Request(IReadOnlyList<Guid>? PlayerIds, Guid? TeamId);

    internal sealed record Command(Guid UserId, Guid MatchId, IReadOnlyList<Guid>? PlayerIds, Guid? TeamId) : ICommand<Response>;

    internal sealed record Invited(Guid Id, string Membership);

    internal sealed record Response(IReadOnlyList<Invited> Players);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.PlayerIds).Must(ids => ids is null or { Count: > 0 and <= MaxPlayers })
                .WithMessage($"1 to {MaxPlayers} players.");
            RuleFor(c => c.PlayerIds).Must((c, ids) => ids is null != c.TeamId is null)
                .WithMessage("Send playerIds or teamId, not both.");
        }
    }

    internal sealed class Handler(
        MatchesDbContext db, MatchStore store, IPlayersQueries players, ITeamsQueries teams, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var chosen = await ChooseAsync(command, cancellationToken);
            var invited = new List<Invited>();
            var result = await store.ChangeAsync(command.MatchId, playerId: null, async lobby =>
            {
                var now = clock.GetUtcNow();
                if (lobby.CheckCaptain(command.UserId, now) is { } refused)
                {
                    return refused;
                }

                if (chosen.IsFailure)
                {
                    return chosen;
                }

                if (lobby.IsFull)
                {
                    return MatchesErrors.MatchFull;
                }

                foreach (var playerId in chosen.Value)
                {
                    var membership = lobby.Find(playerId) is not null
                        ? Membership.Member
                        : await InviteAsync(command, playerId, now, cancellationToken);
                    invited.Add(new Invited(playerId, membership.ToString()));
                }

                return Result.Success();
            }, cancellationToken);

            return result.IsSuccess ? new Response(invited) : result.Error;
        }

        private async Task<Result<IReadOnlyList<Guid>>> ChooseAsync(Command command, CancellationToken cancellationToken)
        {
            if (command.TeamId is { } teamId)
            {
                var team = await teams.GetRosterAsync(teamId, cancellationToken);
                return team is not null && team.Managers.Contains(command.UserId)
                    ? team.Players.Where(id => id != command.UserId).ToList()
                    : MatchesErrors.TeamNotAllowed;
            }

            var ids = command.PlayerIds!.Distinct().ToList();
            var friends = await players.FindFriendsAsync(command.UserId, ids, cancellationToken);
            return ids.All(friends.Contains) ? ids : MatchesErrors.NotAFriend;
        }

        private async Task<Membership> InviteAsync(
            Command command, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var open = await db.OpenJoinAsync(command.MatchId, playerId, cancellationToken);
            if (open is { Kind: JoinKind.Request, IsClosed: false })
            {
                return Membership.RequestSent;   // the captain accepts it on M-22, with the checks of a request
            }

            if (open is null)
            {
                open = new OpenJoin { MatchId = command.MatchId, PlayerId = playerId };
                db.OpenJoins.Add(open);
            }

            if (open.Kind != JoinKind.Invitation)
            {
                (open.Kind, open.IsClosed, open.CreatedBy, open.CreatedAt) = (JoinKind.Invitation, false, command.UserId, now);
            }

            return Membership.Invited;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/invitations", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.PlayerIds, request.TeamId);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
