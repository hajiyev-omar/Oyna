using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>POST /admin/championships/{id}/reopen: a new last day, for a championship that is a team short.</summary>
internal static class ReopenRegistration
{
    internal sealed record Request(DateOnly RegistrationUntil);

    internal sealed record Command(Guid AdminId, Guid Id, DateOnly RegistrationUntil) : ICommand<AdminChampionship>;

    internal sealed class Handler(ChampionshipStore store, ChampionshipViews views) : ICommandHandler<Command, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await store.ChangeAsync(command.Id, (championship, now) =>
            {
                var changed = championship.Reopen(command.RegistrationUntil, now);
                if (changed.IsSuccess)
                {
                    store.Log(command.AdminId, AdminActionType.RegistrationReopened, championship.Id, now,
                        details: $"registrationUntil: {command.RegistrationUntil:yyyy-MM-dd}");
                }

                return Task.FromResult(changed);
            }, cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminAsync(command.Id, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminOne}/reopen", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminChampionship> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.RegistrationUntil), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdminActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
