using System.ComponentModel;
using Championships.Data;
using Championships.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>POST /admin/championships: the first autosave of A-12.</summary>
internal static class CreateDraft
{
    internal sealed record Request : ChampionshipFormRequest
    {
        [Description("New for every championship, the same for a repeat")]
        public Guid RequestId { get; init; }
    }

    internal sealed record Command(Guid AdminId, Guid RequestId, ChampionshipFormRequest Form) : ICommand<Response>;

    internal sealed record Response(bool Created, AdminChampionship Championship);

    internal sealed record Stored(Guid ChampionshipId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.RequestId).NotEmpty();
    }

    internal sealed class Handler(
        ChampionshipsDbContext db, ChampionshipStore store, ChampionshipViews views, IFieldsQueries fields, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var form = command.Form.ToForm();
            if (form.IsFailure)
            {
                return form.Error;
            }

            var hash = form.Value.Hash();
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            if (!await fields.AllExistAsync(form.Value.ComplexIds, cancellationToken))
            {
                return ChampionshipsErrors.ComplexNotFound;
            }

            var now = clock.GetUtcNow();
            var championship = Championship.Create(Guid.NewGuid(), command.AdminId, form.Value, now);
            db.Championships.Add(championship);
            store.Log(command.AdminId, AdminActionType.DraftCreated, championship.Id, now);
            db.Requests.Store(command.AdminId, command.RequestId, hash, StatusCodes.Status201Created, new Stored(championship.Id), now);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return (await ReplayAsync(command, hash, cancellationToken))!;   // a parallel repeat was faster
            }

            return new Response(Created: true, await views.AdminAsync(championship.Id, cancellationToken));
        }

        /// <summary>Null when this request has not created a draft.</summary>
        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.Requests.FindStoredAsync<Stored>(
                command.AdminId, command.RequestId, hash, ChampionshipsErrors.RequestIdReused, cancellationToken);
            return stored is null ? null
                : stored.IsFailure ? stored.Error
                : !await db.Championships.AnyAsync(c => c.Id == stored.Value.ChampionshipId, cancellationToken) ? ChampionshipsErrors.NotFound
                : new Response(Created: false, await views.AdminAsync(stored.Value.ChampionshipId, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(ChampionshipRoutes.Admin, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, request.RequestId, request), cancellationToken);
                    return result.Match(
                        r => r.Created
                            ? Results.Created($"/api/v1/{ChampionshipRoutes.Admin}/{r.Championship.Id}", r.Championship)
                            : Results.Ok(r.Championship),
                        CustomResults.Problem);
                })
                .ForAdminActions()
                .Produces<AdminChampionship>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}

internal static class ComplexChecks
{
    public static async Task<bool> AllExistAsync(
        this IFieldsQueries fields, IReadOnlyCollection<Guid> complexIds, CancellationToken cancellationToken) =>
        complexIds.Count == 0 || (await fields.GetComplexesAsync(complexIds, cancellationToken)).Count == complexIds.Count;
}
