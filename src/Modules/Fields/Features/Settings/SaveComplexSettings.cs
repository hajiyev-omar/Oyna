using System.Text.Json;
using Common.Data;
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
/// PUT /owner/complexes/{complexId}/settings: the whole form of O-08. Amenities and hours apply at once, the rest waits for an admin as one
/// change. Shorter hours cancel nothing and forget no price.
/// </summary>
internal static class SaveComplexSettings
{
    internal sealed record Request(
        int Version,
        string? Name,
        string? Address,
        string? District,
        double? Latitude,
        double? Longitude,
        IReadOnlyList<Guid>? PhotoIds,
        IReadOnlyList<string>? Amenities,
        IReadOnlyList<OpenDay>? Hours);

    internal sealed record Command(Guid OwnerId, Guid ComplexId, Request Form) : ICommand<ComplexSettingsResponse>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Form.Name).Must(n => IsText(n, 100)).WithMessage(Text(100)).OverridePropertyName("Name");
            RuleFor(c => c.Form.Address).Must(a => IsText(a, 300)).WithMessage(Text(300)).OverridePropertyName("Address");
            RuleFor(c => c.Form.District).Must(d => IsText(d, 60)).WithMessage(Text(60)).OverridePropertyName("District");
            RuleFor(c => c.Form.Latitude).NotNull().InclusiveBetween(38, 42).OverridePropertyName("Latitude");
            RuleFor(c => c.Form.Longitude).NotNull().InclusiveBetween(44, 51.5).OverridePropertyName("Longitude");
            RuleFor(c => c.Form.PhotoIds)
                .Must(p => p is { Count: <= ApplicationFile.MaxPhotos } && p.Distinct().Count() == p.Count)
                .WithMessage($"At most {ApplicationFile.MaxPhotos} photos, each once.")
                .OverridePropertyName("PhotoIds");
            RuleFor(c => c.Form.Amenities)
                .Must(a => a is not null && a.All(FieldValues.Amenities.Contains) && a.Distinct().Count() == a.Count)
                .WithMessage($"Amenities, each once: {string.Join(", ", FieldValues.Amenities)}.")
                .OverridePropertyName("Amenities");
        }

        /// <summary>PostgreSQL cannot store a zero character.</summary>
        internal static bool IsText(string? text, int max) => text?.Trim() is { Length: > 0 } clean && clean.Length <= max && !clean.Contains('\0');

        private static string Text(int max) => $"1 to {max} characters.";
    }

    internal sealed class Handler(FieldsDbContext db, SettingsView view, PhotoFiles files, TimeProvider clock)
        : ICommandHandler<Command, ComplexSettingsResponse>
    {
        public async Task<Result<ComplexSettingsResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (OpenDay.Parse(command.ComplexId, command.Form.Hours ?? []) is not { } hours)
            {
                return FieldsErrors.HoursInvalid;
            }

            var saved = await SaveAsync(command, hours, cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            await files.RemoveAsync(saved.Value);
            return (await view.LoadAsync(command.ComplexId, command.OwnerId, cancellationToken))!;
        }

        /// <summary>The keys of the photos that are not used any more.</summary>
        private async Task<Result<IReadOnlyList<string>>> SaveAsync(
            Command command, IReadOnlyList<OpeningHours> hours, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = await ComplexLock.ByIdAsync(db, command.ComplexId, cancellationToken);
            if (complex is null || complex.OwnerId != command.OwnerId)
            {
                return FieldsErrors.ComplexNotFound;
            }

            await db.Entry(complex).Collection(c => c.Photos).LoadAsync(cancellationToken);
            var oldHours = await db.OpeningHours.AsNoTracking().Where(h => h.ComplexId == complex.Id).ToListAsync(cancellationToken);
            var uploads = await db.PhotoUploads.Where(p => p.ComplexId == complex.Id).ToListAsync(cancellationToken);
            var waiting = await db.ComplexChanges.SingleOrDefaultAsync(
                c => c.ComplexId == complex.Id && c.Status == ChangeStatus.Waiting, cancellationToken);

            var (form, visible) = (command.Form, complex.Look());
            var look = new ComplexLook(
                form.Name!.Trim(), form.Address!.Trim(), form.District!.Trim(), form.Latitude!.Value, form.Longitude!.Value, form.PhotoIds!);
            if (look.PhotoIds.Except(visible.PhotoIds).Except(uploads.Select(u => u.Id)).Any())
            {
                return FieldsErrors.PhotoNotFound;
            }

            var hasNewHours = !OpenDay.AreSame(oldHours, hours);
            var hasNewAmenities = !complex.Amenities.ToHashSet().SetEquals(form.Amenities!);
            var hasNewLook = !look.IsSameAs(waiting?.New ?? visible);
            var isOld = form.Version != complex.SettingsVersion;
            if (hasNewHours || hasNewAmenities || hasNewLook)
            {
                if (isOld)
                {
                    return FieldsErrors.SettingsChanged;
                }
            }
            else if (isOld)
            {
                return Result.Success<IReadOnlyList<string>>([]);   // a repeat of a request whose answer was lost
            }

            var now = clock.GetUtcNow();
            if (hasNewHours)
            {
                await ChangeHoursAsync(complex, oldHours, hours, now, cancellationToken);
            }

            if (hasNewAmenities)
            {
                Log(complex, OwnerActionType.AmenitiesChanged, now, JsonSerializer.Serialize(complex.Amenities), JsonSerializer.Serialize(form.Amenities));
                complex.ChangeAmenities(form.Amenities!);
            }

            if (hasNewLook)
            {
                await ChangeLookAsync(complex, waiting, visible, look, now, cancellationToken);
            }

            if (hasNewHours || hasNewAmenities || hasNewLook)
            {
                complex.SettingsSaved();
            }

            var unused = uploads.Where(u => !look.PhotoIds.Contains(u.Id)).ToList();
            db.PhotoUploads.RemoveRange(unused);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success<IReadOnlyList<string>>([.. unused.Select(u => u.StorageKey)]);
        }

        /// <summary>
        /// With the locks of all fields: whoever takes an hour asks for the opening hours under the same lock, so after this commit nobody
        /// takes one that is closed. What was taken before stays.
        /// </summary>
        private async Task ChangeHoursAsync(
            Complex complex, List<OpeningHours> before, IReadOnlyList<OpeningHours> after, DateTimeOffset now, CancellationToken cancellationToken)
        {
            foreach (var id in await db.Fields.Where(f => f.ComplexId == complex.Id).OrderBy(f => f.Id).Select(f => f.Id).ToListAsync(cancellationToken))
            {
                await db.Database.LockFieldAsync(id, cancellationToken);
            }

            await db.OpeningHours.Where(h => h.ComplexId == complex.Id).ExecuteDeleteAsync(cancellationToken);
            db.OpeningHours.AddRange(after);
            Log(complex, OwnerActionType.HoursChanged, now, HistoryLog.Of(before), HistoryLog.Of(after));
        }

        private async Task ChangeLookAsync(
            Complex complex, ComplexChange? waiting, ComplexLook visible, ComplexLook look, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (look.IsSameAs(visible))
            {
                waiting!.Withdraw(now);
                Log(complex, OwnerActionType.ChangeWithdrawn, now, changeId: waiting.Id);
                return;
            }

            if (waiting is not null)
            {
                waiting.Replace(now);
                await db.SaveChangesAsync(cancellationToken);   // before the next one: only one may wait
            }

            var change = ComplexChange.Send(Guid.NewGuid(), complex.Id, visible, look, now);
            db.ComplexChanges.Add(change);
            Log(complex, OwnerActionType.ChangeSent, now, changeId: change.Id);
        }

        private void Log(
            Complex complex, OwnerActionType action, DateTimeOffset now, string? before = null, string? after = null, Guid? changeId = null) =>
            db.OwnerActions.Add(new OwnerAction
            {
                Id = Guid.NewGuid(),
                OwnerId = complex.OwnerId,
                Action = action,
                ComplexId = complex.Id,
                ChangeId = changeId,
                Before = before,
                After = after,
                At = now,
            });
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(SettingsRoutes.Settings, async (
                    Guid complexId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, ComplexSettingsResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, complexId, request), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces<ComplexSettingsResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
