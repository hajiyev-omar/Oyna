using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>
/// The only two ways to a photo: GET /players/me/photo for the player and GET /admin/players/{id}/photo for admins.
/// Staff get theirs with Access.
/// </summary>
internal static class GetPhoto
{
    internal sealed record Response(Stream Content, string ContentType);

    internal sealed record Query(Guid PlayerId) : IQuery<Response>;

    internal sealed class Handler(PlayersDbContext db, IFileStorage storage) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var photo = await db.Players.AsNoTracking()
                .Where(p => p.Id == query.PlayerId)
                .Select(p => new { p.PhotoKey, p.PhotoType })
                .SingleOrDefaultAsync(cancellationToken);

            return photo?.PhotoKey is not null && await storage.OpenAsync(photo.PhotoKey, cancellationToken) is { } content
                ? new Response(content, photo.PhotoType!)
                : PlayersErrors.PhotoNotFound;
        }
    }

    private static async Task<IResult> SendAsync(
        Guid playerId, HttpContext http, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new Query(playerId), cancellationToken);
        return result.Match(
            photo =>
            {
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers.CacheControl = "private, no-store";
                return Results.Stream(photo.Content, photo.ContentType);
            },
            CustomResults.Problem);
    }

    private static RouteHandlerBuilder ProducesPhoto(this RouteHandlerBuilder route) =>
        route.Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png])
            .ProducesProblem(StatusCodes.Status404NotFound);

    internal sealed class MineEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{PlayerRoutes.Me}/photo", (
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) => SendAsync(user.UserId, http, handler, cancellationToken))
                .ForPlayers()
                .ProducesPhoto();
    }

    internal sealed class AdminEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/players/{id:guid}/photo", (
                    Guid id,
                    HttpContext http,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) => SendAsync(id, http, handler, cancellationToken))
                .WithTags("Admin: players")
                .RequireAuthorization(Policies.Admin)
                .ProducesPhoto()
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden);
    }
}
