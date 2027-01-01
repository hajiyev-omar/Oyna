using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Fields.Features.Settings;

/// <summary>POST /owner/complexes/{complexId}/photos: a photo for the form of O-08. Players see it after an approval.</summary>
internal static partial class UploadPhoto
{
    /// <summary>Above the 10 MB of a file, so that a file a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 20 * 1024 * 1024;

    internal sealed record Command(Guid OwnerId, Guid ComplexId, ReadOnlyMemory<byte> Content) : ICommand<Response>;

    internal sealed record Response(Guid Id);

    /// <summary>The file goes first and the row second, as in <see cref="UploadFile"/>: whatever stops the row removes the file again.</summary>
    internal sealed partial class Handler(
        FieldsDbContext db, IFileStorage storage, PhotoFiles files, TimeProvider clock, ILogger<Handler> logger) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            // Cheap refusals before the upload; decided again under the lock.
            if (!await db.Complexes.AnyAsync(c => c.Id == command.ComplexId && c.OwnerId == command.OwnerId, cancellationToken))
            {
                return FieldsErrors.ComplexNotFound;
            }

            if (FileType.Detect(command.Content.Span) is not { } type || type == FileType.Pdf)
            {
                return FieldsErrors.FileTypeNotAllowed;
            }

            if (await CountUnusedAsync(command.ComplexId, cancellationToken) >= PhotoUpload.MaxUnused)
            {
                return FieldsErrors.TooManyUploads;
            }

            var id = Guid.NewGuid();
            var photo = new PhotoUpload
            {
                Id = id,
                ComplexId = command.ComplexId,
                StorageKey = $"complexes/{command.ComplexId}/{id}",
                ContentType = type,
                UploadedAt = clock.GetUtcNow(),
            };

            Result added;
            try
            {
                await storage.SaveAsync(photo.StorageKey, command.Content, type, cancellationToken);
                added = await AddAsync(photo, cancellationToken);
            }
            catch
            {
                if (!await MayBeSavedAsync(id))
                {
                    await files.RemoveAsync([photo.StorageKey]);
                }

                throw;
            }

            if (added.IsFailure)
            {
                await files.RemoveAsync([photo.StorageKey]);
                return added.Error;
            }

            return new Response(id);
        }

        private async Task<Result> AddAsync(PhotoUpload photo, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await ComplexLock.ByIdAsync(db, photo.ComplexId, cancellationToken);
            if (await CountUnusedAsync(photo.ComplexId, cancellationToken) >= PhotoUpload.MaxUnused)
            {
                return FieldsErrors.TooManyUploads;
            }

            db.PhotoUploads.Add(photo);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }

        private async Task<int> CountUnusedAsync(Guid complexId, CancellationToken cancellationToken)
        {
            var waiting = await db.ComplexChanges.AsNoTracking()
                .SingleOrDefaultAsync(c => c.ComplexId == complexId && c.Status == ChangeStatus.Waiting, cancellationToken);
            var used = waiting?.New.PhotoIds ?? [];
            return await db.PhotoUploads.CountAsync(p => p.ComplexId == complexId && !used.Contains(p.Id), cancellationToken);
        }

        /// <summary>A commit can fail on the way back, after the database has saved the row. Then the file must stay.</summary>
        private async Task<bool> MayBeSavedAsync(Guid id)
        {
            try
            {
                return await db.PhotoUploads.AsNoTracking().AnyAsync(p => p.Id == id, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogUnknown(logger, ex, id);
                return true;
            }
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether the photo {PhotoId} was saved; its file is kept")]
        private static partial void LogUnknown(ILogger logger, Exception exception, Guid photoId);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(SettingsRoutes.Photos, async (
                    Guid complexId,
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length > ApplicationFile.MaxBytes)
                    {
                        return CustomResults.Problem(Result.Failure(FieldsErrors.FileTooLarge));
                    }

                    using var content = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(content, cancellationToken);
                    var result = await handler.Handle(new Command(user.UserId, complexId, content.ToArray()), cancellationToken);
                    return result.Match(
                        photo => Results.Created($"/api/v1/owner/complexes/{complexId}/photos/{photo.Id}", photo), CustomResults.Problem);
                })
                .ForOwnerSettings()
                .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
                .RequireRateLimiting(RateLimitPolicies.Uploads)
                .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
                .Produces<Response>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
