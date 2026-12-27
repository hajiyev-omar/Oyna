using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Matches.Features.Disputes;

/// <summary>POST /disputes/{id}/files: photos and a video of a party.</summary>
internal static partial class AddDisputeFile
{
    /// <summary>Above the 50 MB of a video, so that one a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 60 * 1024 * 1024;

    /// <param name="Content">Can seek; the caller disposes it. A video never lies in the memory as a whole.</param>
    internal sealed record Command(Guid UserId, Guid DisputeId, Stream Content) : ICommand<DisputeFileDto>;

    /// <summary>The file goes first and the row second; whatever stops the row removes the file again.</summary>
    internal sealed partial class Handler(
        MatchesDbContext db, IFileStorage storage, TimeProvider clock, ILogger<Handler> logger)
        : ICommandHandler<Command, DisputeFileDto>
    {
        public async Task<Result<DisputeFileDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            var header = new byte[FileType.HeaderBytes];
            var read = await command.Content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            command.Content.Position = 0;
            var video = FileType.DetectVideo(header.AsSpan(0, read));
            var type = video ?? FileType.Detect(header.AsSpan(0, read));
            if (type is null or FileType.Pdf)
            {
                return MatchesErrors.FileTypeNotAllowed;
            }

            if (command.Content.Length > (video is null ? DisputeFile.MaxPhotoBytes : DisputeFile.MaxVideoBytes))
            {
                return MatchesErrors.FileTooLarge;
            }

            // Cheap refusal before the upload; decided again under the lock.
            var dispute = await db.Disputes.AsNoTracking().SingleOrDefaultAsync(d => d.Id == command.DisputeId, cancellationToken);
            if (await CheckAsync(dispute, command.UserId, video is not null, cancellationToken) is { } refused)
            {
                return refused;
            }

            var id = Guid.NewGuid();
            var file = new DisputeFile
            {
                Id = id,
                DisputeId = command.DisputeId,
                PlayerId = command.UserId,
                StorageKey = $"disputes/{command.DisputeId}/{id}",
                ContentType = type,
                SizeBytes = command.Content.Length,
                UploadedAt = clock.GetUtcNow(),
            };

            Result attached;
            try
            {
                await storage.SaveAsync(file.StorageKey, command.Content, type, cancellationToken);
                attached = await AttachAsync(file, video is not null, cancellationToken);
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

            return DisputeFileDto.Of(file);
        }

        private async Task<Result> AttachAsync(DisputeFile file, bool isVideo, CancellationToken cancellationToken)
        {
            // The lock of the match: files of one party cannot pass the limit together, and none comes after the decision.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM matches.matches m WHERE m.id = (SELECT match_id FROM matches.disputes WHERE id = {file.DisputeId}) FOR UPDATE
                """, cancellationToken);
            var dispute = await db.Disputes.AsNoTracking().SingleAsync(d => d.Id == file.DisputeId, cancellationToken);
            if (await CheckAsync(dispute, file.PlayerId, isVideo, cancellationToken) is { } refused)
            {
                return refused;
            }

            db.DisputeFiles.Add(file);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }

        private async Task<Error?> CheckAsync(Dispute? dispute, Guid userId, bool isVideo, CancellationToken cancellationToken)
        {
            if (dispute?.IsParty(userId) != true)
            {
                return MatchesErrors.DisputeNotFound;
            }

            if (!dispute.IsOpen)
            {
                return MatchesErrors.DisputeDecided;
            }

            var count = await db.DisputeFiles.CountAsync(
                f => f.DisputeId == dispute.Id && f.PlayerId == userId && f.ContentType.StartsWith("video/") == isVideo, cancellationToken);
            return count >= (isVideo ? DisputeFile.MaxVideos : DisputeFile.MaxPhotos) ? MatchesErrors.TooManyFiles : null;
        }

        /// <summary>
        /// A commit can fail on the way back, after the database has saved the row. Then the file must stay. When the
        /// database does not answer, an unused file is the smaller harm.
        /// </summary>
        private async Task<bool> MayBeAttachedAsync(Guid id)
        {
            try
            {
                return await db.DisputeFiles.AsNoTracking().AnyAsync(f => f.Id == id, CancellationToken.None);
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

        [LoggerMessage(Level = LogLevel.Warning, Message = "The file {Key} is not used but could not be removed")]
        private static partial void LogOrphan(ILogger logger, Exception exception, string key);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether the file {FileId} was saved; it is kept")]
        private static partial void LogUnknown(ILogger logger, Exception exception, Guid fileId);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{DisputeRoutes.One}/files", async (
                    Guid id,
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, DisputeFileDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    await using var content = file.OpenReadStream();   // a large form lies in a temporary file
                    var result = await handler.Handle(new Command(user.UserId, id, content), cancellationToken);
                    return result.Match(
                        saved => Results.Json(saved, statusCode: StatusCodes.Status201Created), CustomResults.Problem);
                })
                .ForParties()
                .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
                .RequireRateLimiting(RateLimitPolicies.Uploads)
                .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
                .Produces<DisputeFileDto>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
