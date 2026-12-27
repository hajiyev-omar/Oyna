using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Community.Features;

/// <summary>GET /forum/topics/{id}: screen M-40.</summary>
internal static class GetTopic
{
    internal sealed record Query(Guid Id, Guid UserId, string? Cursor, int PageSize) : IQuery<TopicView>;

    internal sealed class Handler(ForumViews views) : IQueryHandler<Query, TopicView>
    {
        public Task<Result<TopicView>> Handle(Query query, CancellationToken cancellationToken) =>
            views.TopicAsync(query.Id, query.UserId, query.Cursor, query.PageSize, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ForumRoutes.Topic, async (
                    Guid id,
                    IUserContext user,
                    IQueryHandler<Query, TopicView> handler,
                    CancellationToken cancellationToken,
                    string? cursor = null,
                    int pageSize = ForumChecks.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(id, user.UserId, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<TopicView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
