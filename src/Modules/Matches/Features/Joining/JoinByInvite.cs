using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Joining;

/// <summary>POST /match-invites/{code}/join: a place at once, without the rating range (F18).</summary>
internal static class JoinByInvite
{
    internal sealed record Command(Guid UserId, string Code, Guid RequestId) : ICommand<Response>;

    internal sealed record Response(Guid MatchId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.RequestId).NotEmpty();
    }

    internal sealed class Handler(
        MatchesDbContext db, MatchStore store, Admission admission, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (InviteCodes.Parse(command.Code) is not { } code)
            {
                return MatchesErrors.InviteNotFound;
            }

            // Before the code is looked up: a repeat works also when the captain has replaced the link.
            var hash = RequestHash.Of("invite", code);
            if (await db.FindStoredAsync<Response>(command.UserId, command.RequestId, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            if (await players.FindAsync(command.UserId, cancellationToken) is not { } player)
            {
                return MatchesErrors.ProfileNotFound;
            }

            var matchId = await db.Matches.Where(m => m.InviteCode == code).Select(m => m.Id).SingleOrDefaultAsync(cancellationToken);
            var result = await store.ChangeAsync(matchId, command.UserId, async lobby =>
            {
                var stored = await db.FindStoredAsync<Response>(command.UserId, command.RequestId, hash, cancellationToken);
                if (stored is not null)
                {
                    return stored;
                }

                if (lobby.Match.InviteCode != code)
                {
                    return MatchesErrors.InviteNotFound;
                }

                var now = clock.GetUtcNow();
                if (lobby.Find(command.UserId) is null)
                {
                    if (lobby.CheckOpen(now) is { } notOpen)
                    {
                        return notOpen;
                    }

                    var open = await db.OpenJoinAsync(matchId, command.UserId, cancellationToken);
                    if (open?.Kind != JoinKind.Invitation && lobby.NeedsInvitation(command.UserId))
                    {
                        return MatchesErrors.InvitationNeeded;
                    }

                    var admitted = await admission.AdmitAsync(
                        lobby, command.UserId, SeatSource.Invite, player.IsNew, open, cancellationToken);
                    if (admitted.IsFailure)
                    {
                        return admitted;
                    }
                }

                db.Store(command.UserId, command.RequestId, hash, StatusCodes.Status200OK, new Response(matchId), now);
                return Result.Success();
            }, cancellationToken);

            return result.IsSuccess ? new Response(matchId)
                : result.Error == MatchesErrors.MatchNotFound ? MatchesErrors.InviteNotFound
                : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.Invite}/join", async (
                    string code,
                    JoinRequest request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, code, request.RequestId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForLobby()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
