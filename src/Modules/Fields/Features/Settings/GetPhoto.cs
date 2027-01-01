using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Fields.Features.Admin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features.Settings;

/// <summary>
/// Photos that players may not see yet: GET /owner/complexes/{complexId}/photos/{photoId} for the owner, and
/// GET /admin/complex-changes/{id}/photos/{photoId} for an admin, only those of the change.
/// </summary>
internal static class GetPhoto
{
    internal sealed record OwnerQuery(Guid OwnerId, Guid ComplexId, Guid PhotoId) : IQuery<GetFile.Response>;

    internal sealed record AdminQuery(Guid ChangeId, Guid PhotoId) : IQuery<GetFile.Response>;

    internal sealed class OwnerHandler(FieldsDbContext db, IFileStorage storage) : IQueryHandler<OwnerQuery, GetFile.Response>
    {
        public async Task<Result<GetFile.Response>> Handle(OwnerQuery query, CancellationToken cancellationToken) =>
            await db.Complexes.AnyAsync(c => c.Id == query.ComplexId && c.OwnerId == query.OwnerId, cancellationToken)
                ? await OpenAsync(db, storage, query.ComplexId, query.PhotoId, cancellationToken)
                : FieldsErrors.FileNotFound;
    }

    internal sealed class AdminHandler(FieldsDbContext db, IFileStorage storage) : IQueryHandler<AdminQuery, GetFile.Response>
    {
        public async Task<Result<GetFile.Response>> Handle(AdminQuery query, CancellationToken cancellationToken)
        {
            var change = await db.ComplexChanges.AsNoTracking().SingleOrDefaultAsync(c => c.Id == query.ChangeId, cancellationToken);
            return change is not null && change.Old.PhotoIds.Concat(change.New.PhotoIds).Contains(query.PhotoId)
                ? await OpenAsync(db, storage, change.ComplexId, query.PhotoId, cancellationToken)
                : FieldsErrors.FileNotFound;
        }
    }

    private static async Task<Result<GetFile.Response>> OpenAsync(
        FieldsDbContext db, IFileStorage storage, Guid complexId, Guid photoId, CancellationToken cancellationToken)
    {
        // In one query: an approval moves a photo from one table to the other.
        var photo = await db.ComplexPhotos.Where(p => p.ComplexId == complexId && p.Id == photoId).Select(p => new { p.StorageKey, p.ContentType })
            .Union(db.PhotoUploads.Where(p => p.ComplexId == complexId && p.Id == photoId).Select(p => new { p.StorageKey, p.ContentType }))
            .SingleOrDefaultAsync(cancellationToken);
        return photo is not null && await storage.OpenAsync(photo.StorageKey, cancellationToken) is { } content
            ? new GetFile.Response(content, photo.ContentType, Name: null)
            : FieldsErrors.FileNotFound;
    }

    internal sealed class OwnerEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{SettingsRoutes.Photos}/{{photoId:guid}}", async (
                    Guid complexId,
                    Guid photoId,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<OwnerQuery, GetFile.Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new OwnerQuery(user.UserId, complexId, photoId), cancellationToken);
                    return result.Match(file => GetFile.Send(http, file, GetFile.Private), CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png]);
    }

    internal sealed class AdminEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChangeRoutes.One}/photos/{{photoId:guid}}", async (
                    Guid id,
                    Guid photoId,
                    HttpContext http,
                    IQueryHandler<AdminQuery, GetFile.Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new AdminQuery(id, photoId), cancellationToken);
                    return result.Match(file => GetFile.Send(http, file, GetFile.Private), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png])
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
