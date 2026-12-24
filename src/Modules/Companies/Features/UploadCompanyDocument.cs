using System.ComponentModel;
using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Companies.Features;

/// <summary>PUT /company-applications/mine/documents/{kind}.</summary>
internal static partial class UploadCompanyDocument
{
    /// <summary>Above the 10 MB of a file, so that a file a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 20 * 1024 * 1024;

    internal sealed record Command(Guid UserId, FileKind Kind, string Name, ReadOnlyMemory<byte> Content) : ICommand<CompanyFileDto>;

    /// <summary>
    /// The storage has no transactions, so the file goes first and the row second. Whatever stops the row (an error, a
    /// refusal under the lock) removes the file again; a replaced file is removed after the commit.
    /// </summary>
    internal sealed partial class Handler(
        CompaniesDbContext db, IFileStorage storage, TimeProvider clock, ILogger<Handler> logger)
        : ICommandHandler<Command, CompanyFileDto>
    {
        public async Task<Result<CompanyFileDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.Content.Length > ApplicationFile.MaxBytes)
            {
                return CompaniesErrors.FileTooLarge;
            }

            if (!ApplicationFile.IsPdf(command.Content.Span))
            {
                return CompaniesErrors.FileTypeNotAllowed;
            }

            // Cheap refusal before the upload; decided again under the lock.
            var application = await db.Applications.AsNoTracking()
                .SingleOrDefaultAsync(a => a.ApplicantId == command.UserId, cancellationToken);
            if (application is null)
            {
                return CompaniesErrors.ApplicationNotFound;
            }

            if (!application.IsEditable)
            {
                return CompaniesErrors.ApplicationLocked;
            }

            var id = Guid.NewGuid();
            var file = new ApplicationFile
            {
                Id = id,
                ApplicationId = application.Id,
                Kind = command.Kind,
                Name = SafeName(command.Name),
                ContentType = ApplicationFile.Pdf,
                SizeBytes = command.Content.Length,
                StorageKey = ApplicationFile.KeyOf(application.Id, id),
                UploadedAt = clock.GetUtcNow(),
            };

            Result<string?> attached;
            try
            {
                await storage.SaveAsync(file.StorageKey, command.Content, file.ContentType, cancellationToken);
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

            return CompanyFileDto.Of(file);
        }

        /// <summary>The key of the document this one replaced, if any.</summary>
        private async Task<Result<string?>> AttachAsync(Guid userId, ApplicationFile file, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.OfUserAsync(db, userId, cancellationToken);
            if (application is null || !application.IsEditable)
            {
                return CompaniesErrors.ApplicationLocked;
            }

            var current = db.ApplicationFiles.Where(f => f.ApplicationId == application.Id && f.Kind == file.Kind);
            var replaced = await current.Select(f => f.StorageKey).SingleOrDefaultAsync(cancellationToken);
            await current.ExecuteDeleteAsync(cancellationToken);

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

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{CompanyRoutes.Mine}/documents/{{kind}}", async (
                    [Description("Registration")] string kind,
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, CompanyFileDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (DocumentKinds.Parse(kind) is not { } document)
                    {
                        return CustomResults.Problem(Result.Failure(DocumentKinds.Unknown));
                    }

                    if (file.Length > ApplicationFile.MaxBytes)
                    {
                        return CustomResults.Problem(Result.Failure(CompaniesErrors.FileTooLarge));
                    }

                    using var content = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(content, cancellationToken);
                    var command = new Command(user.UserId, document, file.FileName, content.ToArray());
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
                .RequireRateLimiting(RateLimitPolicies.Uploads)
                .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
                .Produces<CompanyFileDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
