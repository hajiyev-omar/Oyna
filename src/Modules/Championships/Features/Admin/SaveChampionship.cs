using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>PUT /admin/championships/{id}: autosave of a draft, or a change of what may still be changed.</summary>
internal static class SaveChampionship
{
    internal sealed record Request : ChampionshipFormRequest
    {
        public int Version { get; init; }
    }

    internal sealed record Command(Guid AdminId, Guid Id, int Version, ChampionshipFormRequest Form) : ICommand<AdminChampionship>;

    internal sealed class Handler(ChampionshipStore store, GameStore games, ChampionshipViews views, IFieldsQueries fields)
        : ICommandHandler<Command, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Command command, CancellationToken cancellationToken)
        {
            var form = command.Form.ToForm();
            if (form.IsFailure)
            {
                return form.Error;
            }

            if (!await fields.AllExistAsync(form.Value.ComplexIds, cancellationToken))
            {
                return ChampionshipsErrors.ComplexNotFound;
            }

            var result = await games.ChangeAsync(command.Id, (tournament, now) =>
            {
                var championship = tournament.Championship;
                var changes = championship.Save(form.Value, command.Version, now);
                if (changes.IsFailure)
                {
                    return changes;
                }

                if (tournament.Outside() is { Count: > 0 } outside)
                {
                    return ChampionshipsErrors.GamesOutside(outside);
                }

                if (changes.Value.Count > 0 && championship.Status != ChampionshipStatus.Draft)
                {
                    store.Log(
                        command.AdminId, AdminActionType.Changed, championship.Id, now,
                        details: string.Join('\n', changes.Value.Select(c => $"{c.Name}: {c.From ?? "-"} → {c.To ?? "-"}")));
                }

                return Result.Success();
            }, cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminAsync(command.Id, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(ChampionshipRoutes.AdminOne, async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminChampionship> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.Version, request), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdminActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
