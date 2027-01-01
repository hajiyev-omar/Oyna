using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features;

/// <summary>
/// The only two ways out of the storage: GET /field-applications/{id}/files/{fileId} for the applicant and admins, and
/// GET /fields/photos/{photoId} for everyone while the complex is visible.
/// </summary>
internal static class GetFile
{
    internal sealed record Response(Stream Content, string ContentType, string? Name);

    internal sealed record ApplicationFileQuery(Guid UserId, bool IsAdmin, Guid ApplicationId, Guid FileId) : IQuery<Response>;

    internal sealed record PhotoQuery(Guid PhotoId) : IQuery<Response>;

    internal sealed class ApplicationFileHandler(FieldsDbContext db, IFileStorage storage)
        : IQueryHandler<ApplicationFileQuery, Response>
    {
        public async Task<Result<Response>> Handle(ApplicationFileQuery query, CancellationToken cancellationToken)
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
                : FieldsErrors.FileNotFound;
        }
    }

    internal sealed class PhotoHandler(FieldsDbContext db, IFileStorage storage, TimeProvider clock)
        : IQueryHandler<PhotoQuery, Response>
    {
        public async Task<Result<Response>> Handle(PhotoQuery query, CancellationToken cancellationToken)
        {
            var photo = await db.Complexes.AsNoTracking()
                .Where(Complex.VisibleAt(clock.GetUtcNow()))
                .SelectMany(c => c.Photos)
                .Where(p => p.Id == query.PhotoId)
                .Select(p => new { p.StorageKey, p.ContentType })
                .SingleOrDefaultAsync(cancellationToken);

            return photo is not null && await storage.OpenAsync(photo.StorageKey, cancellationToken) is { } content
                ? new Response(content, photo.ContentType, Name: null)
                : FieldsErrors.FileNotFound;
        }
    }

    public const string Private = "private, no-store";

    public static IResult Send(HttpContext http, Response file, string cacheControl)
    {
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = cacheControl;
        return Results.Stream(file.Content, file.ContentType, file.Name);
    }

    internal sealed class ApplicationFileEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("field-applications/{id:guid}/files/{fileId:guid}", async (
                    Guid id,
                    Guid fileId,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<ApplicationFileQuery, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var query = new ApplicationFileQuery(user.UserId, http.User.IsInRole(Roles.Admin), id, fileId);
                    var result = await handler.Handle(query, cancellationToken);
                    return result.Match(file => Send(http, file, Private), CustomResults.Problem);
                })
                .ForApplicants()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Pdf, additionalContentTypes: [FileType.Jpeg, FileType.Png])
                .ProducesProblem(StatusCodes.Status404NotFound);
    }

    internal sealed class PhotoEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields/photos/{photoId:guid}", async (
                    Guid photoId,
                    HttpContext http,
                    IQueryHandler<PhotoQuery, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new PhotoQuery(photoId), cancellationToken);
                    // Short: a hidden complex must disappear soon.
                    return result.Match(file => Send(http, file, "public, max-age=300"), CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png])
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
