using System.ComponentModel;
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

/// <summary>GET /admin/complex-changes/{id}: old and new side by side.</summary>
internal static class GetChange
{
    internal sealed record Response(
        Guid Id,
        Guid ComplexId,
        string ComplexName,
        string CompanyName,
        string District,
        [property: Description("Name, Address, District, Location or Photos")] IReadOnlyList<string> Changed,
        [property: Description("Waiting, Approved, Rejected, Replaced or Withdrawn")] string Status,
        DateTimeOffset SentAt,
        DateTimeOffset? DecidedAt,
        Guid OwnerId,
        ComplexLook Old,
        ComplexLook New,
        string? Reason);

    internal sealed record Query(Guid Id) : IQuery<Response>;

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.ComplexChanges.AsNoTracking().SingleOrDefaultAsync(c => c.Id == query.Id, cancellationToken) is not { } change)
            {
                return FieldsErrors.ChangeNotFound;
            }

            var complex = await db.Complexes.AsNoTracking().SingleAsync(c => c.Id == change.ComplexId, cancellationToken);
            return new Response(
                change.Id, complex.Id, change.Old.Name, complex.CompanyName, change.Old.District, [.. change.Changed.Select(p => p.ToString())],
                change.Status.ToString(), change.SentAt, change.DecidedBy is null ? null : change.ClosedAt, complex.OwnerId,
                change.Old, change.New, change.Reason);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChangeRoutes.One, async (Guid id, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
