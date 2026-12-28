using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Matches.Data;
using Matches.Domain;
using Matches.Features.Scores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Disputes;

/// <summary>
/// POST /matches/{id}/disputes: another score than the accepted one (M-26), or "bu o deyildi". The key against repeats is what
/// it is about: one dispute about the score, one about a player.
/// </summary>
internal static class OpenDispute
{
    internal sealed record Request(
        [property: AllowedValues("Score", "Person")] string Kind,
        [property: Description("For Score: what it was in your eyes")] ScoreDto? Score,
        [property: Description("For Person: who was not that person")] Guid? PlayerId,
        string Text);

    internal sealed record Command(Guid UserId, Guid MatchId, string Kind, ScoreDto? Score, Guid? PlayerId, string Text) : ICommand<Response>;

    internal sealed record Response(bool Created, DisputeView Dispute);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Kind).Must(k => ExactEnum.Parse<DisputeKind>(k) is not null)
                .WithMessage($"The kind is one of: {string.Join(", ", Enum.GetNames<DisputeKind>())}.");
            RuleFor(c => c.Score).Must((c, s) => s is not null == (c.Kind == nameof(DisputeKind.Score)))
                .WithMessage("A score for a dispute about the score, and only for it.");
            RuleFor(c => c.Score).Must(s => s is null || (s.ScoreA is >= 0 and <= Score.Max && s.ScoreB is >= 0 and <= Score.Max))
                .WithMessage($"A side has 0 to {Score.Max} goals.");
            RuleFor(c => c.PlayerId).Must((c, id) => id is not null == (c.Kind == nameof(DisputeKind.Person)))
                .WithMessage("A player for a dispute about a person, and only for it.");
            RuleFor(c => c.Text).ValidStatement();
        }
    }

    internal sealed class Handler(ResultStore results, MatchesDbContext db, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var (id, created) = (Guid.Empty, false);
            var result = await results.ChangeAsync(command.MatchId, sheet =>
            {
                var before = sheet.Disputes.Count;
                var opened = command.Score is { } score
                    ? sheet.OpenDispute(command.UserId, new Score(score.ScoreA, score.ScoreB), command.Text, now)
                    : sheet.Report(command.UserId, command.PlayerId!.Value, command.Text, now);
                if (opened.IsFailure)
                {
                    return opened.Error;
                }

                (id, created) = (opened.Value.Id, sheet.Disputes.Count > before);
                return Result.Success();
            }, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error;
            }

            var (saved, dispute) = (await results.ReadDisputeAsync(id, cancellationToken))!.Value;
            return new Response(created, await DisputeView.LoadAsync(saved, dispute, db, players, command.UserId, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/disputes", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, id, request.Kind, request.Score, request.PlayerId, ReasonRules.Clean(request.Text));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/disputes/{r.Dispute.Id}", r.Dispute) : Results.Ok(r.Dispute),
                        CustomResults.Problem);
                })
                .ForParties()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<DisputeView>()
                .Produces<DisputeView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
