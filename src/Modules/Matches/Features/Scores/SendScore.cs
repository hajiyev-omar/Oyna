using System.ComponentModel;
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

namespace Matches.Features.Scores;

/// <summary>POST /matches/{id}/score (M-26b). The key against repeats is the side: it has one score.</summary>
internal static class SendScore
{
    internal sealed record Request(
        [property: Description("Ağlar, the side of the captain of the match")] int ScoreA,
        [property: Description("Qaralar")] int ScoreB);

    internal sealed record Command(Guid UserId, Guid MatchId, int ScoreA, int ScoreB) : ICommand<ResultView>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.ScoreA).InclusiveBetween(0, Score.Max);
            RuleFor(c => c.ScoreB).InclusiveBetween(0, Score.Max);
        }
    }

    internal sealed class Handler(ResultStore results, IPlayersQueries players, TimeProvider clock) : ICommandHandler<Command, ResultView>
    {
        public async Task<Result<ResultView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var score = new Score(command.ScoreA, command.ScoreB);
            var result = await results.ChangeAsync(
                command.MatchId, sheet => sheet.SendScore(command.UserId, score, clock.GetUtcNow()), cancellationToken);
            if (result.IsFailure)
            {
                return result.Error;
            }

            var saved = (await results.ReadAsync(command.MatchId, cancellationToken))!;
            return await ResultView.LoadAsync(saved, players, command.UserId, clock.GetUtcNow(), cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/score", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, ResultView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(
                        new Command(user.UserId, id, request.ScoreA, request.ScoreB), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForResults()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<ResultView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
