using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Matches.Features.Disputes;

/// <summary>GET /disputes/{id}/files/{fileId}: the only way to a file, for the party who added it and for admins.</summary>
internal static class GetDisputeFile
{
    internal sealed record Response(Stream Content, string ContentType);

    internal sealed record Query(Guid UserId, bool IsAdmin, Guid DisputeId, Guid FileId) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IFileStorage storage) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var file = await db.DisputeFiles.AsNoTracking()
                .Where(f => f.Id == query.FileId && f.DisputeId == query.DisputeId && (query.IsAdmin || f.PlayerId == query.UserId))
                .Select(f => new { f.StorageKey, f.ContentType })
                .SingleOrDefaultAsync(cancellationToken);
            return file is not null && await storage.OpenAsync(file.StorageKey, cancellationToken) is { } content
                ? new Response(content, file.ContentType)
                : MatchesErrors.FileNotFound;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{DisputeRoutes.One}/files/{{fileId:guid}}", async (
                    Guid id,
                    Guid fileId,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var query = new Query(user.UserId, http.User.IsInRole(Roles.Admin), id, fileId);
                    var result = await handler.Handle(query, cancellationToken);
                    return result.Match(
                        file =>
                        {
                            http.Response.Headers.XContentTypeOptions = "nosniff";
                            http.Response.Headers.CacheControl = "private, no-store";
                            return Results.Stream(file.Content, file.ContentType);
                        },
                        CustomResults.Problem);
                })
                .ForParties()
                .Produces(
                    StatusCodes.Status200OK,
                    contentType: FileType.Jpeg,
                    additionalContentTypes: [FileType.Png, FileType.Mp4, FileType.QuickTime]);
    }
}
