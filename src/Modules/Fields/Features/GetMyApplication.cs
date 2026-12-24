using Common.Endpoints;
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

/// <summary>GET /field-applications/mine: the caller's latest application (O-02, O-03).</summary>
internal static class GetMyApplication
{
    internal sealed record Query(Guid UserId) : IQuery<ApplicationDto>;

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, ApplicationDto>
    {
        public async Task<Result<ApplicationDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var application = await db.Applications.AsNoTracking()
                .Where(a => a.ApplicantId == query.UserId)
                .OrderByDescending(a => a.Number)
                .FirstOrDefaultAsync(cancellationToken);

            return application is null
                ? FieldsErrors.ApplicationNotFound
                : await ApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(FieldRoutes.Mine, async (
                    IUserContext user, IQueryHandler<Query, ApplicationDto> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<ApplicationDto>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
