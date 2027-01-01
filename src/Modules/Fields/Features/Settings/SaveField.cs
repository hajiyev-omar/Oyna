using System.Text.Json;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Fields.Features.Settings;

/// <summary>PUT /owner/fields/{fieldId} (O-09): applies at once. What is booked stays, also on a field that is switched off.</summary>
internal static class SaveField
{
    internal sealed record Request(
        int Version, string? Name, string? Format, string? Surface, bool? IsActive, bool Indoor = false, int? LengthMeters = null, int? WidthMeters = null);

    internal sealed record Command(Guid OwnerId, Guid FieldId, int Version, FieldLook Look, bool? IsActive) : ICommand<FieldSettingsResponse>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.IsActive).NotNull();
            RuleFor(c => c.Look).SetValidator(new FieldLookValidator()).OverridePropertyName(string.Empty);
        }
    }

    internal sealed class Handler(
        FieldsDbContext db, IDbContextOutbox<FieldsDbContext> outbox, FieldSettingsView view, TimeProvider clock)
        : ICommandHandler<Command, FieldSettingsResponse>
    {
        public async Task<Result<FieldSettingsResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            var complexId = await db.Fields.Where(f => f.Id == command.FieldId).Select(f => f.ComplexId).SingleOrDefaultAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = await ComplexLock.ByIdAsync(db, complexId, cancellationToken);
            if (complex is null || complex.OwnerId != command.OwnerId)
            {
                return FieldsErrors.FieldNotFound;
            }

            var field = await db.Fields.SingleAsync(f => f.Id == command.FieldId, cancellationToken);
            var (old, isActive) = (field.Look, command.IsActive!.Value);
            if (old != command.Look || field.IsActive != isActive)   // otherwise also a repeat of a request whose answer was lost
            {
                if (field.Version != command.Version)
                {
                    return FieldsErrors.FieldChanged;
                }

                // Whoever takes an hour asks for the switch under this lock, and a hold becomes a match under it.
                await db.Database.LockFieldAsync(field.Id, cancellationToken);
                if (!old.PlaysLike(command.Look) && await view.HasPlayersAsync(field.Id, cancellationToken))
                {
                    return FieldsErrors.FieldHasBookings;
                }

                await ChangeAsync(field, command, old, isActive);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await outbox.FlushOutgoingMessagesAsync();
            }

            return (await view.LoadAsync(command.FieldId, command.OwnerId, cancellationToken))!;
        }

        private async Task ChangeAsync(Field field, Command command, FieldLook old, bool isActive)
        {
            var now = clock.GetUtcNow();
            if (old != command.Look)
            {
                Log(OwnerActionType.FieldChanged, ToJson(old), ToJson(command.Look));
            }

            if (field.IsActive != isActive)
            {
                Log(isActive ? OwnerActionType.FieldSwitchedOn : OwnerActionType.FieldSwitchedOff);
            }

            field.Change(command.Look, isActive);
            if (old.Name != field.Name)
            {
                await outbox.PublishAsync(new FieldDetailsChangedV1(Guid.NewGuid(), now, field.Version, field.ComplexId, field.Id));
            }

            void Log(OwnerActionType action, string? before = null, string? after = null) => db.OwnerActions.Add(new OwnerAction
            {
                Id = Guid.NewGuid(),
                OwnerId = command.OwnerId,
                Action = action,
                ComplexId = field.ComplexId,
                FieldId = field.Id,
                Before = before,
                After = after,
                At = now,
            });
        }

        private static string ToJson(FieldLook look) => JsonSerializer.Serialize(look, JsonSerializerOptions.Web);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(SettingsRoutes.OneField, async (
                    Guid fieldId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, FieldSettingsResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var look = new FieldLook(
                        request.Name?.Trim()!, request.Format!, request.Surface!, request.Indoor, request.LengthMeters, request.WidthMeters);
                    var result = await handler.Handle(
                        new Command(user.UserId, fieldId, request.Version, look, request.IsActive), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces<FieldSettingsResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
