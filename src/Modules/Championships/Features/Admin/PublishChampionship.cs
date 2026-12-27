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

/// <summary>POST /admin/championships/{id}/publish: what the admin saw is published, not what somebody saved after.</summary>
internal static class PublishChampionship
{
    internal sealed record Request(int Version);

    internal sealed record Command(Guid AdminId, Guid Id, int Version) : ICommand<AdminChampionship>;

    internal sealed class Handler(ChampionshipStore store, ChampionshipViews views) : ICommandHandler<Command, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await store.ChangeAsync(command.Id, (championship, now) =>
            {
                var changed = championship.Publish(command.Version, now);
                if (changed.IsSuccess)
                {
                    store.Log(command.AdminId, AdminActionType.Published, championship.Id, now);
                }

                return Task.FromResult(changed);
            }, cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminAsync(command.Id, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminOne}/publish", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminChampionship> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.Version), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdminActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
