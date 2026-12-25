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

/// <summary>POST /matches/{id}/seats: "kapitan yazıb" of M-18d. The friend is not asked, so leaving is never late for them.</summary>
internal static class WriteInFriend
{
    internal sealed record Request(Guid RequestId, Guid PlayerId);

    internal sealed record Command(Guid UserId, Guid MatchId, Guid RequestId, Guid PlayerId) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.PlayerId).NotEmpty();
        }
    }

    internal sealed class Handler(
        MatchesDbContext db, MatchStore store, Admission admission, IPlayersQueries players, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var hash = RequestHash.Of("write-in", (command.MatchId, command.PlayerId));
            var friend = (await players.FindFriendsAsync(command.UserId, [command.PlayerId], cancellationToken)).Count == 1
                ? await players.FindAsync(command.PlayerId, cancellationToken)
                : null;
            return await store.ChangeAsync(command.MatchId, command.PlayerId, async lobby =>
            {
                var stored = await db.FindStoredAsync<MembershipResponse>(command.UserId, command.RequestId, hash, cancellationToken);
                if (stored is not null)
                {
                    return stored;
                }

                var now = clock.GetUtcNow();
                if (lobby.CheckCaptain(command.UserId, now) is { } refused)
                {
                    return refused;
                }

                if (lobby.Find(command.PlayerId) is null)
                {
                    if (friend is null)
                    {
                        return MatchesErrors.NotAFriend;
                    }

                    if (lobby.WasIn(command.PlayerId))
                    {
                        return MatchesErrors.InvitationNeeded;
                    }

                    // A friend who has asked for the place is not written in: the usual rules of leaving stay.
                    var open = await db.OpenJoinAsync(command.MatchId, command.PlayerId, cancellationToken);
                    var source = open is { Kind: JoinKind.Request, IsClosed: false } ? SeatSource.Request : SeatSource.WrittenIn;
                    var admitted = await admission.AdmitAsync(
                        lobby, command.PlayerId, source, friend.IsNew, open, cancellationToken);
                    if (admitted.IsFailure)
                    {
                        return admitted;
                    }
                }

                db.Store(
                    command.UserId, command.RequestId, hash, StatusCodes.Status204NoContent,
                    MembershipResponse.Of(Membership.Member), now);
                return Result.Success();
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/seats", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.RequestId, request.PlayerId);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForCaptain()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
