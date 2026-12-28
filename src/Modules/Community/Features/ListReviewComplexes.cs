using Access.Contracts;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Community.Features;

/// <summary>GET /forum/complexes: the list "Meydança" of M-41. Only a hint, <see cref="CreateTopic"/> asks again.</summary>
internal static class ListReviewComplexes
{
    internal sealed record Item(Guid Id, string Name, bool CanReview);

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Query(Guid UserId) : IQuery<Response>;

    internal sealed class Handler(IFieldsQueries fields, IAccessQueries access, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var played = await access.GetPlayedComplexesAsync(query.UserId, now, cancellationToken);
            var complexes = await fields.GetVisibleComplexesAsync(now, cancellationToken);
            return new Response(
                [.. complexes.Select(c => new Item(c.Id, c.Name, played.Contains(c.Id))).OrderBy(c => c.CanReview ? 0 : 1)]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("forum/complexes", async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>();
    }
}
