using Common.Endpoints;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features.Admin;

/// <summary>GET /admin/company-applications/{id}: the card of A-06. A draft is not shown: it was not sent yet.</summary>
internal static class GetCompanyApplication
{
    internal sealed record Query(Guid Id) : IQuery<CompanyApplicationDto>;

    internal sealed class Handler(CompaniesDbContext db) : IQueryHandler<Query, CompanyApplicationDto>
    {
        public async Task<Result<CompanyApplicationDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var application = await db.Applications.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == query.Id && a.Status != ApplicationStatus.Draft, cancellationToken);

            return application is null
                ? CompaniesErrors.ApplicationNotFound
                : await CompanyApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/company-applications/{id:guid}", async (
                    Guid id, IQueryHandler<Query, CompanyApplicationDto> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<CompanyApplicationDto>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
