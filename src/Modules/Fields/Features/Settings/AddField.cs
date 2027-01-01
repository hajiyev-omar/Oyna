using System.Security.Cryptography;
using System.Text.Json;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features.Settings;

/// <summary>
/// POST /owner/complexes/{complexId}/fields (O-09): needs no admin. Without prices it is not for sale, so players see it only after O-10.
/// </summary>
internal static class AddField
{
    internal sealed record Request(
        Guid RequestId, string? Name, string? Format, string? Surface, bool Indoor = false, int? LengthMeters = null, int? WidthMeters = null);

    internal sealed record Command(Guid OwnerId, Guid ComplexId, Guid RequestId, FieldLook Look) : ICommand<Response>;

    internal sealed record Response(bool Created, FieldSettingsResponse Field);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.Look).SetValidator(new FieldLookValidator()).OverridePropertyName(string.Empty);
        }
    }

    internal sealed class Handler(FieldsDbContext db, FieldSettingsView view, TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = await ComplexLock.ByIdAsync(db, command.ComplexId, cancellationToken);
            if (complex is null || complex.OwnerId != command.OwnerId)
            {
                return FieldsErrors.ComplexNotFound;
            }

            var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command.Look));
            var fields = await db.Fields.AsNoTracking().Where(f => f.ComplexId == complex.Id).ToListAsync(cancellationToken);
            if (fields.SingleOrDefault(f => f.RequestId == command.RequestId) is { } earlier)
            {
                return earlier.RequestHash.AsSpan().SequenceEqual(hash)
                    ? await ViewAsync(created: false, earlier.Id)
                    : FieldsErrors.RequestPayloadMismatch;
            }

            if (fields.Count >= Field.MaxPerComplex)
            {
                return FieldsErrors.TooManyFields;
            }

            var now = clock.GetUtcNow();
            var field = Field.Create(
                Guid.NewGuid(), complex.Id, fields.Select(f => f.Position).DefaultIfEmpty(-1).Max() + 1, command.Look, now, command.RequestId, hash);
            db.Fields.Add(field);
            db.OwnerActions.Add(new OwnerAction
            {
                Id = Guid.NewGuid(),
                OwnerId = command.OwnerId,
                Action = OwnerActionType.FieldAdded,
                ComplexId = complex.Id,
                FieldId = field.Id,
                After = JsonSerializer.Serialize(command.Look, JsonSerializerOptions.Web),
                At = now,
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await ViewAsync(created: true, field.Id);

            async Task<Response> ViewAsync(bool created, Guid id) =>
                new(created, (await view.LoadAsync(id, command.OwnerId, cancellationToken))!);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(SettingsRoutes.NewField, async (
                    Guid complexId, Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var look = new FieldLook(
                        request.Name?.Trim()!, request.Format!, request.Surface!, request.Indoor, request.LengthMeters, request.WidthMeters);
                    var result = await handler.Handle(new Command(user.UserId, complexId, request.RequestId, look), cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/owner/fields/{r.Field.Id}", r.Field) : Results.Ok(r.Field), CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces<FieldSettingsResponse>(StatusCodes.Status201Created)
                .Produces<FieldSettingsResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
