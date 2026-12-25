using System.ComponentModel.DataAnnotations;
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

namespace Matches.Features;

/// <summary>PUT /matches/{id}/conditions ("Şərtləri dəyiş" of M-18c). Players and open requests stay.</summary>
internal static class ChangeConditions
{
    internal sealed record Request(
        [property: AllowedValues("Closed", "Open", "OpenByRequest")] string Access, int? RatingMin, int? RatingMax, string? NeededPosition);

    internal sealed record Command(
        Guid UserId, Guid MatchId, string Access, int? RatingMin, int? RatingMax, string? NeededPosition)
        : ICommand<MatchView>, IConditionsForm;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => Include(new ConditionsRules());
    }

    internal sealed class Handler(MatchesDbContext db, MatchStore store, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, MatchView>
    {
        public async Task<Result<MatchView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var result = await store.ChangeAsync(command.MatchId, playerId: null, lobby =>
            {
                if (lobby.CheckCaptain(command.UserId, now) is { } refused)
                {
                    return Task.FromResult<Result>(refused);
                }

                lobby.Match.Change(((IConditionsForm)command).ToConditions());
                return Task.FromResult(Result.Success());
            }, cancellationToken);
            return result.IsSuccess
                ? (await MatchView.LoadAsync(db, players, command.MatchId, command.UserId, now, cancellationToken))!
                : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{MatchRoutes.One}/conditions", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command, MatchView> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, id, request.Access, request.RatingMin, request.RatingMax, request.NeededPosition);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<MatchView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
