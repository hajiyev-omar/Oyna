using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Players.Contracts;
using Players.Data;
using Players.Domain;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Players.Features;

/// <summary>PUT /players/me/photo: the photo staff compare at the entry (F20).</summary>
internal static partial class UploadMyPhoto
{
    /// <summary>Above the 10 MB of a photo, so that one a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 20 * 1024 * 1024;

    internal sealed record Command(Guid UserId, ReadOnlyMemory<byte> Content) : ICommand<MyProfile>;

    /// <summary>
    /// The storage has no transactions, so the file goes first and the row second. Whatever stops the row removes the
    /// file again; the replaced photo is removed after the commit.
    /// </summary>
    internal sealed partial class Handler(
        PlayersDbContext db,
        IDbContextOutbox<PlayersDbContext> outbox,
        IFileStorage storage,
        IMatchesQueries matches,
        IOptions<PlayersOptions> options,
        TimeProvider clock,
        ILogger<Handler> logger) : ICommandHandler<Command, MyProfile>
    {
        public async Task<Result<MyProfile>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.Content.Length > Player.MaxPhotoBytes)
            {
                return PlayersErrors.PhotoTooLarge;
            }

            var type = FileType.Detect(command.Content.Span);
            if (type is not (FileType.Jpeg or FileType.Png))
            {
                return PlayersErrors.PhotoTypeNotAllowed;
            }

            var current = await db.Players.AsNoTracking()
                .Where(p => p.Id == command.UserId)
                .Select(p => new { HasPhoto = p.PhotoKey != null })
                .SingleOrDefaultAsync(cancellationToken);
            if (current is null)
            {
                return PlayersErrors.ProfileNotFound;
            }

            if (current.HasPhoto && await PlaysSoonAsync(command.UserId, cancellationToken))
            {
                return PlayersErrors.PhotoLocked;
            }

            var key = $"players/{command.UserId}/{Guid.NewGuid()}";
            string? replaced;
            try
            {
                await storage.SaveAsync(key, command.Content, type, cancellationToken);
                replaced = await AttachAsync(command.UserId, key, type, cancellationToken);
            }
            catch
            {
                if (!await MayBeAttachedAsync(key))
                {
                    await RemoveAsync(key);
                }

                throw;
            }

            if (replaced is not null)
            {
                await RemoveAsync(replaced);
            }

            return (await MyProfile.LoadAsync(db, command.UserId, options.Value.NewMatches, cancellationToken))!;
        }

        private async Task<bool> PlaysSoonAsync(Guid userId, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            return (await matches.GetActiveMatchesAsync(userId, cancellationToken))
                .Any(m => m.StartsAt - options.Value.PhotoLock <= now && now < m.EndsAt);
        }

        /// <summary>The key of the photo this one replaced, if any.</summary>
        private async Task<string?> AttachAsync(Guid userId, string key, string type, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var player = (await PlayerLock.ByIdAsync(db, userId, cancellationToken))!;   // profiles are never deleted
            var now = clock.GetUtcNow();
            var replaced = player.SetPhoto(key, type, now);
            await outbox.PublishAsync(new PlayerSelfieAcceptedV1(
                Guid.NewGuid(), now, now.ToUnixTimeMilliseconds(), userId, player.SelfieStatus.ToString()));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return replaced;
        }

        /// <summary>
        /// A commit can fail on the way back, after the database has saved the row. Then the file must stay. When the
        /// database does not answer, an unused file is the smaller harm.
        /// </summary>
        private async Task<bool> MayBeAttachedAsync(string key)
        {
            try
            {
                return await db.Players.AsNoTracking().AnyAsync(p => p.PhotoKey == key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogUnknown(logger, ex, key);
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

        [LoggerMessage(Level = LogLevel.Warning, Message = "The photo {Key} is not used any more but could not be removed")]
        private static partial void LogOrphan(ILogger logger, Exception exception, string key);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether the photo {Key} was saved; it is kept")]
        private static partial void LogUnknown(ILogger logger, Exception exception, string key);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{PlayerRoutes.Me}/photo", async (
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, MyProfile> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length > Player.MaxPhotoBytes)
                    {
                        return CustomResults.Problem(Result.Failure(PlayersErrors.PhotoTooLarge));
                    }

                    using var content = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(content, cancellationToken);
                    var result = await handler.Handle(new Command(user.UserId, content.ToArray()), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
                .RequireRateLimiting(RateLimitPolicies.Uploads)
                .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
                .Produces<MyProfile>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
