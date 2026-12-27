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

/// <summary>POST /admin/championships/{id}/cancel: the players see the reason, and hours that have not begun are free again.</summary>
internal static class CancelChampionship
{
    internal sealed record Request([property: Description("Shown to the players as is")] string Reason);

    internal sealed record Command(Guid AdminId, Guid Id, string Reason) : ICommand<AdminChampionship>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason).ValidReason();
    }

    internal sealed class Handler(ChampionshipStore store, GameStore games, ChampionshipViews views) : ICommandHandler<Command, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await games.ChangeAsync(command.Id, (tournament, now) =>
            {
                var changed = tournament.Cancel(command.Reason, command.AdminId, now);
                if (changed.IsSuccess)
                {
                    store.Log(command.AdminId, AdminActionType.Cancelled, command.Id, now, reason: command.Reason);
                }

                return changed;
            }, cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminAsync(command.Id, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminOne}/cancel", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminChampionship> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, ReasonRules.Clean(request.Reason)), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdminActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
