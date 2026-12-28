using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /owner/complexes: the selector of O-11.</summary>
internal static class ListMyComplexes
{
    internal sealed record Query(Guid OwnerId) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Item(Guid Id, string Name, string Address, int FieldCount);

    internal sealed class Handler(IFieldsQueries fields) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var complexes = await fields.GetComplexesOfOwnerAsync(query.OwnerId, cancellationToken);
            return new Response([.. complexes.Select(c => new Item(c.Id, c.Name, c.Address, c.Fields.Count))]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("owner/complexes", async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Owner: complexes")
                .RequireAuthorization(Policies.Owner)
                .Produces<Response>()
                .Produces(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
