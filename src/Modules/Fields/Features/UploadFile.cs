using System.ComponentModel;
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

namespace Fields.Features;

/// <summary>PUT /field-applications/mine/documents/{kind} and POST /field-applications/mine/photos.</summary>
internal static partial class UploadFile
{
    /// <summary>Above the 10 MB of a file, so that a file a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 20 * 1024 * 1024;

    internal sealed record Command(Guid UserId, FileKind Kind, string Name, ReadOnlyMemory<byte> Content) : ICommand<FileDto>;

    /// <summary>
    /// The storage has no transactions, so the file goes first and the row second. Whatever stops the row (an error, a
    /// refusal under the lock) removes the file again; a replaced file is removed after the commit.
    /// </summary>
    internal sealed partial class Handler(
        FieldsDbContext db, IFileStorage storage, TimeProvider clock, ILogger<Handler> logger) : ICommandHandler<Command, FileDto>
    {
        public async Task<Result<FileDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.Content.Length > ApplicationFile.MaxBytes)
            {
                return FieldsErrors.FileTooLarge;
            }

            if (FileType.Detect(command.Content.Span) is not { } type
                || (command.Kind == FileKind.Photo && type == FileType.Pdf))
            {
                return FieldsErrors.FileTypeNotAllowed;
            }

            // Cheap refusal before the upload; decided again under the lock.
            var latest = await db.Applications.AsNoTracking()
                .Where(a => a.ApplicantId == command.UserId)
                .OrderByDescending(a => a.Number)
                .FirstOrDefaultAsync(cancellationToken);
            if (latest is null)
            {
                return FieldsErrors.ApplicationNotFound;
            }

            if (!latest.IsEditable)
            {
                return FieldsErrors.ApplicationLocked;
            }

            var id = Guid.NewGuid();
            var file = new ApplicationFile
            {
                Id = id,
                ApplicationId = latest.Id,
                Kind = command.Kind,
                Name = SafeName(command.Name),
                ContentType = type,
                SizeBytes = command.Content.Length,
                StorageKey = $"applications/{latest.Id}/{id}",
                UploadedAt = clock.GetUtcNow(),
            };

            Result<string?> attached;
            try
            {
                await storage.SaveAsync(file.StorageKey, command.Content, type, cancellationToken);
                attached = await AttachAsync(command.UserId, file, cancellationToken);
            }
            catch
            {
                if (!await MayBeAttachedAsync(id))
                {
                    await RemoveAsync(file.StorageKey);
                }

                throw;
            }

            if (attached.IsFailure)
            {
                await RemoveAsync(file.StorageKey);
                return attached.Error;
            }

            if (attached.Value is { } replaced)
            {
                await RemoveAsync(replaced);
            }

            return FileDto.Of(file);
        }

        /// <summary>The key of the document this one replaced, if any.</summary>
        private async Task<Result<string?>> AttachAsync(Guid userId, ApplicationFile file, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.LatestOfAsync(db, userId, cancellationToken);
            if (application is null || application.Id != file.ApplicationId || !application.IsEditable)
            {
                return FieldsErrors.ApplicationLocked;
            }

            string? replaced = null;
            if (file.Kind == FileKind.Photo)
            {
                var photos = await db.ApplicationFiles.CountAsync(
                    f => f.ApplicationId == application.Id && f.Kind == FileKind.Photo, cancellationToken);
                if (photos >= ApplicationFile.MaxPhotos)
                {
                    return FieldsErrors.TooManyPhotos;
                }
            }
            else
            {
                replaced = await db.ApplicationFiles
                    .Where(f => f.ApplicationId == application.Id && f.Kind == file.Kind)
                    .Select(f => f.StorageKey)
                    .SingleOrDefaultAsync(cancellationToken);
                await db.ApplicationFiles
                    .Where(f => f.ApplicationId == application.Id && f.Kind == file.Kind)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            db.ApplicationFiles.Add(file);
            application.Touch(file.UploadedAt);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(replaced);
        }

        /// <summary>
        /// A commit can fail on the way back, after the database has saved the row. Then the file must stay. When the
        /// database does not answer, an unused file is the smaller harm.
        /// </summary>
        private async Task<bool> MayBeAttachedAsync(Guid id)
        {
            try
            {
                return await db.ApplicationFiles.AsNoTracking().AnyAsync(f => f.Id == id, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogUnknown(logger, ex, id);
                return true;
            }
        }

        private async Task RemoveAsync(string key)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogOrphan(logger, ex, key);
            }
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "The file {Key} is not used any more but could not be removed")]
        private static partial void LogOrphan(ILogger logger, Exception exception, string key);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether the file {FileId} was saved; it is kept")]
        private static partial void LogUnknown(ILogger logger, Exception exception, Guid fileId);
    }

    /// <summary>For display only: no path, no control characters, at most 200 characters.</summary>
    internal static string SafeName(string? name)
    {
        var last = (name ?? string.Empty).Split('/', '\\')[^1];
        var clean = string.Concat(last.Where(c => !char.IsControl(c))).Trim();
        return clean.Length switch
        {
            0 => "file",
            > 200 => clean[^200..],
            _ => clean,
        };
    }

    private static async Task<Result<FileDto>> HandleAsync(
        IFormFile file,
        FileKind kind,
        IUserContext user,
        ICommandHandler<Command, FileDto> handler,
        CancellationToken cancellationToken)
    {
        if (file.Length > ApplicationFile.MaxBytes)
        {
            return FieldsErrors.FileTooLarge;
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);
        var command = new Command(user.UserId, kind, file.FileName, content.ToArray());
        return await handler.Handle(command, cancellationToken);
    }

    private static RouteHandlerBuilder ForUploads(this RouteHandlerBuilder route) =>
        route.ForApplicants()
            .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
            .RequireRateLimiting(RateLimitPolicies.Uploads)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status429TooManyRequests);

    internal sealed class DocumentEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{FieldRoutes.Mine}/documents/{{kind}}", async (
                    [Description("Registration, DirectorId or Lease")] string kind,
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, FileDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (DocumentKinds.Parse(kind) is not { } document)
                    {
                        return CustomResults.Problem(Result.Failure(DocumentKinds.Unknown));
                    }

                    var result = await HandleAsync(file, document, user, handler, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForUploads()
                .Produces<FileDto>();
    }

    internal sealed class PhotoEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{FieldRoutes.Mine}/photos", async (
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, FileDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await HandleAsync(file, FileKind.Photo, user, handler, cancellationToken);
                    return result.Match(
                        saved => Results.Json(saved, statusCode: StatusCodes.Status201Created), CustomResults.Problem);
                })
                .ForUploads()
                .Produces<FileDto>(StatusCodes.Status201Created);
    }
}

internal static class DocumentKinds
{
    public static readonly Error Unknown = Error.Validation(
        "Validation.Kind", $"The kind is one of: {string.Join(", ", ApplicationFile.Documents)}.");

    /// <summary>Exact names only: Enum.Parse would also take numbers.</summary>
    public static FileKind? Parse(string kind) =>
        ApplicationFile.Documents.Where(d => d.ToString() == kind).Select(d => (FileKind?)d).SingleOrDefault();
}
