using Common.Endpoints;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features.Admin;

/// <summary>GET /admin/field-applications/{id}: screen A-04. A draft is not shown: it was not sent yet.</summary>
internal static class GetApplication
{
    internal sealed record Query(Guid Id) : IQuery<ApplicationDto>;

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, ApplicationDto>
    {
        public async Task<Result<ApplicationDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var application = await db.Applications.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == query.Id && a.Status != ApplicationStatus.Draft, cancellationToken);

            return application is null
                ? FieldsErrors.ApplicationNotFound
                : await ApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/field-applications/{id:guid}", async (
                    Guid id, IQueryHandler<Query, ApplicationDto> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<ApplicationDto>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
