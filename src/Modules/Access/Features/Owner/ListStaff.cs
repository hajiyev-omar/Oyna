using Access.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Access.Features.Owner;

/// <summary>GET /owner/staff (O-11): everybody who works at the complexes of the caller.</summary>
internal static class ListStaff
{
    internal sealed record Query(Guid OwnerId) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<StaffMemberDto> Items);

    internal sealed class Handler(AccessDbContext db, IFieldsQueries fields, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var names = (await fields.GetComplexesOfOwnerAsync(query.OwnerId, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
            var ids = names.Keys.ToArray();
            return new Response(await StaffMemberDto.ListAsync(
                db, db.Staff.Where(s => ids.Contains(s.ComplexId) && s.RemovedAt == null), names, clock.GetUtcNow(),
                cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(OwnerRoutes.Staff, async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwners()
                .Produces<Response>();
    }
}
