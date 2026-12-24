using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features;

/// <summary>GET /company-applications/{id}/files/{fileId}, for the applicant and admins: the only way out of the storage.</summary>
internal static class GetCompanyFile
{
    internal sealed record Response(Stream Content, string ContentType, string Name);

    internal sealed record Query(Guid UserId, bool IsAdmin, Guid ApplicationId, Guid FileId) : IQuery<Response>;

    internal sealed class Handler(CompaniesDbContext db, IFileStorage storage) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            // An admin sees nothing of a draft: it was not sent to anyone yet.
            var file = await db.ApplicationFiles.AsNoTracking()
                .Where(f => f.Id == query.FileId && f.ApplicationId == query.ApplicationId)
                .Where(f => db.Applications.Any(a => a.Id == f.ApplicationId
                    && (a.ApplicantId == query.UserId || (query.IsAdmin && a.Status != ApplicationStatus.Draft))))
                .Select(f => new { f.StorageKey, f.ContentType, f.Name })
                .SingleOrDefaultAsync(cancellationToken);

            return file is not null && await storage.OpenAsync(file.StorageKey, cancellationToken) is { } content
                ? new Response(content, file.ContentType, file.Name)
                : CompaniesErrors.FileNotFound;
        }
    }

    private static IResult Send(HttpContext http, Response file)
    {
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = "private, no-store";
        return Results.Stream(file.Content, file.ContentType, file.Name);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("company-applications/{id:guid}/files/{fileId:guid}", async (
                    Guid id,
                    Guid fileId,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var query = new Query(user.UserId, http.User.IsInRole(Roles.Admin), id, fileId);
                    var result = await handler.Handle(query, cancellationToken);
                    return result.Match(file => Send(http, file), CustomResults.Problem);
                })
                .ForApplicants()
                .Produces(StatusCodes.Status200OK, contentType: ApplicationFile.Pdf)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
