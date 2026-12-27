using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Features;

/// <summary>GET /forum: screen M-38.</summary>
internal static class GetForum
{
    internal sealed record SectionView(string Section, int Topics);

    internal sealed record Response(
        IReadOnlyList<SectionView> Sections, IReadOnlyList<TopicCard> Popular, DateTimeOffset? WritingBannedUntil);

    internal sealed record Query(Guid UserId) : IQuery<Response>;

    internal sealed class Handler(CommunityDbContext db, ForumStore store, ForumViews views, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var counts = await db.VisibleTopics().GroupBy(t => t.Section).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
            var popular = await db.Scored(db.VisibleTopics().Where(t => t.PinnedAt == null), now)
                .Where(s => s.Score > 0)
                .OrderByDescending(s => s.Score).ThenByDescending(s => s.Topic.CreatedAt).ThenBy(s => s.Topic.Id)
                .Take(ForumRules.MaxPopular)
                .Select(s => s.Topic)
                .ToListAsync(cancellationToken);
            return new Response(
                [.. Enum.GetValues<ForumSection>().Select(s => new SectionView(s.ToString(), counts.GetValueOrDefault(s)))],
                await views.CardsAsync(popular, cancellationToken),
                await store.BannedUntilAsync(query.UserId, now, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ForumRoutes.Forum, async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>();
    }
}
