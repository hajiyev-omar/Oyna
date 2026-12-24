using Common.Endpoints;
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

/// <summary>GET /company-applications/mine: the caller's application (H-02).</summary>
internal static class GetMyCompanyApplication
{
    internal sealed record Query(Guid UserId) : IQuery<CompanyApplicationDto>;

    internal sealed class Handler(CompaniesDbContext db) : IQueryHandler<Query, CompanyApplicationDto>
    {
        public async Task<Result<CompanyApplicationDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var application = await db.Applications.AsNoTracking()
                .Where(a => a.ApplicantId == query.UserId)
                .SingleOrDefaultAsync(cancellationToken);

            return application is null
                ? CompaniesErrors.ApplicationNotFound
                : await CompanyApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(CompanyRoutes.Mine, async (
                    IUserContext user, IQueryHandler<Query, CompanyApplicationDto> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<CompanyApplicationDto>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
