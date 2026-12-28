using Common.Endpoints;
using Common.Messaging;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Community.Features.Admin;

/// <summary>GET /admin/forum/messages/{id}: the right side of A-14. The only place where the text of a hidden message is given out.</summary>
internal static class GetMessage
{
    internal sealed record TextView(Guid Id, AuthorView? Author, bool IsOfficial, string Text, bool IsHidden, DateTimeOffset CreatedAt)
    {
        public static TextView Of(Message message, IReadOnlyDictionary<Guid, PlayerSummary> players) => new(
            message.Id, AuthorView.Of(message.AuthorId, players), message.AuthorId is null, message.Text, message.IsHidden, message.CreatedAt);
    }

    internal sealed record TopicPart(Guid Id, string Section, string Title, ComplexView? Complex, TextView First);

    internal sealed record ComplaintView(AuthorView? Player, string Reason, string? Comment, DateTimeOffset At, string? Decision);

    internal sealed record PastView(int HiddenMessages, DateTimeOffset? WritingBannedUntil);

    internal sealed record Response(
        TextView Message, TopicPart Topic, IReadOnlyList<ReasonCount> Reasons, IReadOnlyList<ComplaintView> Complaints, PastView AuthorPast);

    internal sealed record Query(Guid MessageId) : IQuery<Response>;

    internal sealed class Handler(CommunityDbContext db, ForumStore store, IPlayersQueries players, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.Messages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == query.MessageId, cancellationToken) is not { } message)
            {
                return CommunityErrors.MessageNotFound;
            }

            var topic = await db.Topics.AsNoTracking().SingleAsync(t => t.Id == message.TopicId, cancellationToken);
            var first = message.IsFirst
                ? message
                : await db.Messages.AsNoTracking().SingleAsync(m => m.Id == topic.Id, cancellationToken);
            var complaints = await db.Complaints.AsNoTracking()
                .Where(c => c.MessageId == message.Id)
                .OrderBy(c => c.Decision == null ? 0 : 1).ThenBy(c => c.At).ThenBy(c => c.PlayerId)
                .ToListAsync(cancellationToken);
            var hidden = message.AuthorId is null ? 0 : await db.Messages.CountAsync(
                m => m.AuthorId == message.AuthorId && m.HiddenAt != null && m.Id != message.Id, cancellationToken);
            var people = await players.GetSummariesAsync(
                [.. complaints.Select(c => (Guid?)c.PlayerId).Append(message.AuthorId).Append(first.AuthorId).OfType<Guid>().Distinct()],
                cancellationToken);

            return new Response(
                TextView.Of(message, people),
                new TopicPart(topic.Id, topic.Section.ToString(), topic.Title, ComplexView.Of(topic), TextView.Of(first, people)),
                ReasonCount.Of(complaints.Where(c => c.Decision is null).Select(c => c.Reason)),
                [
                    .. complaints.Select(c => new ComplaintView(
                        AuthorView.Of(c.PlayerId, people), c.Reason.ToString(), c.Comment, c.At, c.Decision?.ToString())),
                ],
                new PastView(hidden, await store.BannedUntilAsync(message.AuthorId, clock.GetUtcNow(), cancellationToken)));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ForumRoutes.AdminMessage, async (
                    Guid id, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
