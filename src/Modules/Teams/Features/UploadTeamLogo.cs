using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Players.Contracts;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>PUT /teams/{id}/logo: the square logo of M-30, sent by the captain.</summary>
internal static partial class UploadTeamLogo
{
    /// <summary>Above the 10 MB of a logo, so that one a little too big still gets our error and not a bare 413.</summary>
    private const int MaxRequestBytes = 20 * 1024 * 1024;

    internal sealed record Command(Guid UserId, Guid TeamId, ReadOnlyMemory<byte> Content) : ICommand<TeamView>;

    /// <summary>
    /// The storage has no transactions, so the file goes first and the row second. Whatever stops the row removes the
    /// file again; the replaced logo is removed after the commit.
    /// </summary>
    internal sealed partial class Handler(
        TeamsDbContext db,
        IPlayersQueries players,
        IFileStorage storage,
        IOptions<TeamsOptions> options,
        TimeProvider clock,
        ILogger<Handler> logger) : ICommandHandler<Command, TeamView>
    {
        public async Task<Result<TeamView>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.Content.Length > Team.MaxLogoBytes)
            {
                return TeamsErrors.LogoTooLarge;
            }

            var type = FileType.Detect(command.Content.Span);
            if (type is not (FileType.Jpeg or FileType.Png) || ImageSize.Read(command.Content.Span) is not { } size)
            {
                return TeamsErrors.LogoTypeNotAllowed;
            }

            if (size.Width != size.Height)
            {
                return TeamsErrors.LogoNotSquare;
            }

            if (size.Width < Team.MinLogoPixels)
            {
                return TeamsErrors.LogoTooSmall;
            }

            // Before the storage: most refusals should not write a file. The lock checks the role again.
            if (!await db.Teams.AnyAsync(t => t.Id == command.TeamId, cancellationToken))
            {
                return TeamsErrors.TeamNotFound;
            }

            if (!await db.Members.AnyAsync(
                    m => m.TeamId == command.TeamId && m.PlayerId == command.UserId && m.Role == TeamRole.Captain, cancellationToken))
            {
                return TeamsErrors.NotAllowed;
            }

            var key = $"teams/{command.TeamId}/{Guid.NewGuid()}";
            string? replaced = null;
            try
            {
                await storage.SaveAsync(key, command.Content, type, cancellationToken);
                var attached = await RosterStore.ChangeAsync(db, command.TeamId, roster =>
                {
                    if (!roster.IsCaptain(command.UserId))
                    {
                        return Task.FromResult<Result>(TeamsErrors.NotAllowed);
                    }

                    replaced = roster.Team.SetLogo(key, type, clock.GetUtcNow());
                    return Task.FromResult(Result.Success());
                }, cancellationToken);
                if (attached.IsFailure)
                {
                    await RemoveAsync(key);
                    return attached.Error;
                }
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

            return (await TeamView.LoadAsync(
                db, players, command.TeamId, command.UserId, options.Value.NewMatches, cancellationToken))!;
        }

        /// <summary>
        /// A commit can fail on the way back, after the database has saved the row. Then the file must stay. When the
        /// database does not answer, an unused file is the smaller harm.
        /// </summary>
        private async Task<bool> MayBeAttachedAsync(string key)
        {
            try
            {
                return await db.Teams.AsNoTracking().AnyAsync(t => t.LogoKey == key, CancellationToken.None);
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

        [LoggerMessage(Level = LogLevel.Warning, Message = "The logo {Key} is not used any more but could not be removed")]
        private static partial void LogOrphan(ILogger logger, Exception exception, string key);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether the logo {Key} was saved; it is kept")]
        private static partial void LogUnknown(ILogger logger, Exception exception, string key);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{TeamRoutes.One}/logo", async (
                    Guid id,
                    IFormFile file,
                    IUserContext user,
                    ICommandHandler<Command, TeamView> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length > Team.MaxLogoBytes)
                    {
                        return CustomResults.Problem(Result.Failure(TeamsErrors.LogoTooLarge));
                    }

                    using var content = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(content, cancellationToken);
                    var result = await handler.Handle(new Command(user.UserId, id, content.ToArray()), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForTeams()
                .DisableAntiforgery()   // the token is in a header, a foreign page cannot send it
                .RequireRateLimiting(RateLimitPolicies.Uploads)
                .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
                .Produces<TeamView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status413PayloadTooLarge)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
