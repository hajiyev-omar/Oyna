using System.ComponentModel;
using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>
/// PUT /admin/championships/{id}/games/{gameId}/result: the first entry and a correction. The table, the next rounds and the end of
/// the championship follow in the same transaction.
/// </summary>
internal static class SetGameResult
{
    private const int MaxGoals = 99;

    internal sealed record GoalRequest(Guid PlayerId, int Count);

    internal sealed record Request(
        [property: Description("What the admin sees now")] int ResultNo,
        [property: Description("Played or Technical")] string Kind,
        int? ScoreA,
        int? ScoreB,
        int? PenaltiesA,
        int? PenaltiesB,
        IReadOnlyList<GoalRequest>? Goals,
        [property: Description("Only for Technical")] Guid? LoserTeamId);

    internal sealed record Command(
        Guid AdminId,
        Guid Id,
        Guid GameId,
        int ResultNo,
        string Kind,
        int? ScoreA,
        int? ScoreB,
        int? PenaltiesA,
        int? PenaltiesB,
        IReadOnlyList<GoalRequest> Goals,
        Guid? LoserTeamId) : ICommand<AdminGameView>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Kind).Must(k => ExactEnum.Parse<ResultKind>(k) is not null)
                .WithMessage($"The kind is one of: {string.Join(", ", Enum.GetNames<ResultKind>())}.");
            When(c => c.Kind == nameof(ResultKind.Played), () =>
            {
                RuleFor(c => c.ScoreA).NotNull().InclusiveBetween(0, MaxGoals);
                RuleFor(c => c.ScoreB).NotNull().InclusiveBetween(0, MaxGoals);
                RuleFor(c => c.PenaltiesA).InclusiveBetween(0, MaxGoals);
                RuleFor(c => c.PenaltiesB).InclusiveBetween(0, MaxGoals);
                RuleFor(c => c.Goals).Cascade(CascadeMode.Stop)
                    .Must(goals => goals.All(g => g?.Count is >= 1 and <= MaxGoals)).WithMessage($"A player has 1 to {MaxGoals} goals.")
                    .Must(goals => goals.DistinctBy(g => g.PlayerId).Count() == goals.Count).WithMessage("A player is there once.");
                RuleFor(c => c.LoserTeamId).Null();
            }).Otherwise(() =>
            {
                RuleFor(c => c.LoserTeamId).NotNull();
                RuleFor(c => c.ScoreA).Null();
                RuleFor(c => c.ScoreB).Null();
                RuleFor(c => c.PenaltiesA).Null();
                RuleFor(c => c.PenaltiesB).Null();
                RuleFor(c => c.Goals).Empty();
            });
        }
    }

    internal sealed class Handler(GameStore store, GameViews views) : ICommandHandler<Command, AdminGameView>
    {
        public async Task<Result<AdminGameView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var form = new ResultForm(
                ExactEnum.Parse<ResultKind>(command.Kind)!.Value, command.ScoreA, command.ScoreB, command.PenaltiesA, command.PenaltiesB,
                [.. command.Goals.Select(g => (g.PlayerId, g.Count))], command.LoserTeamId);
            var result = await store.ChangeAsync(
                command.Id,
                (tournament, now) => tournament.Find(command.GameId) is { } game
                    ? tournament.SetResult(game, form, command.ResultNo, command.AdminId, now)
                    : ChampionshipsErrors.GameNotFound,
                cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminOneAsync(command.Id, command.GameId, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{ChampionshipRoutes.AdminGame}/result", async (
                    Guid id,
                    Guid gameId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminGameView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(
                        new Command(
                            user.UserId, id, gameId, request.ResultNo, request.Kind, request.ScoreA, request.ScoreB, request.PenaltiesA,
                            request.PenaltiesB, request.Goals ?? [], request.LoserTeamId),
                        cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForGameActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
