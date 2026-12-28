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

namespace Matches.Features.Joining;

/// <summary>POST /matches/{id}/join (M-21): a place at once or a request, as the captain wants. An invited player always joins.</summary>
internal static class JoinMatch
{
    internal sealed record Command(Guid UserId, Guid MatchId, Guid RequestId) : ICommand<MembershipResponse>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.RequestId).NotEmpty();
    }

    internal sealed class Handler(
        MatchesDbContext db, MatchStore store, Admission admission, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, MembershipResponse>
    {
        public async Task<Result<MembershipResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (await players.FindAsync(command.UserId, cancellationToken) is not { } player)
            {
                return MatchesErrors.ProfileNotFound;
            }

            var hash = RequestHash.Of("join", command.MatchId);
            MembershipResponse? answer = null;
            var result = await store.ChangeAsync(command.MatchId, command.UserId, async lobby =>
            {
                var stored = await db.FindStoredAsync<MembershipResponse>(command.UserId, command.RequestId, hash, cancellationToken);
                if (stored is not null)
                {
                    answer = stored.IsSuccess ? stored.Value : null;
                    return stored;
                }

                var joined = await JoinAsync(lobby, command.UserId, player, cancellationToken);
                if (joined.IsSuccess)
                {
                    answer = MembershipResponse.Of(joined.Value);
                    db.Store(command.UserId, command.RequestId, hash, StatusCodes.Status200OK, answer, clock.GetUtcNow());
                }

                return joined;
            }, cancellationToken);

            return result.IsSuccess ? answer! : result.Error;
        }

        private async Task<Result<Membership>> JoinAsync(
            Lobby lobby, Guid playerId, PlayerSummary player, CancellationToken cancellationToken)
        {
            if (lobby.Find(playerId) is not null)
            {
                return Membership.Member;
            }

            var now = clock.GetUtcNow();
            if (lobby.CheckOpen(now) is { } notOpen)
            {
                return notOpen;
            }

            var open = await db.OpenJoinAsync(lobby.Match.Id, playerId, cancellationToken);
            var invited = open?.Kind == JoinKind.Invitation;
            var atOnce = invited || lobby.Match.Access == MatchAccess.Open;
            if (!atOnce && open is { IsClosed: false })
            {
                return Membership.RequestSent;
            }

            if (lobby.IsFull)
            {
                return MatchesErrors.MatchFull;
            }

            if (!invited && lobby.CheckOpenList(playerId, player.Rating, player.IsNew) is { } refused)
            {
                return refused;
            }

            if (atOnce)
            {
                var source = invited ? SeatSource.Invite : SeatSource.Join;
                var admitted = await admission.AdmitAsync(lobby, playerId, source, player.IsNew, open, cancellationToken);
                return admitted.IsSuccess ? Membership.Member : admitted.Error;
            }

            if (await admission.CheckAsync(lobby, playerId, cancellationToken) is { } busy)
            {
                return busy;
            }

            if (open is null)
            {
                open = new OpenJoin { MatchId = lobby.Match.Id, PlayerId = playerId, Kind = JoinKind.Request, CreatedBy = playerId };
                db.OpenJoins.Add(open);
            }

            (open.IsClosed, open.CreatedAt) = (false, now);
            return Membership.RequestSent;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/join", async (
                    Guid id,
                    JoinRequest request,
                    IUserContext user,
                    ICommandHandler<Command, MembershipResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.RequestId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForLobby()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<MembershipResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
