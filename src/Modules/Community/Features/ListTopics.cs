using System.ComponentModel;
using System.Globalization;
using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Common.Validation;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Features;

/// <summary>GET /forum/topics: screen M-39. Pinned topics come first in both tabs, on the first page and in addition to it.</summary>
internal static class ListTopics
{
    internal enum Sort
    {
        New,
        Popular,
    }

    internal sealed record Response(int Total, IReadOnlyList<TopicCard> Items, string? NextCursor);

    internal sealed record Query(string? Section, string Sort, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(CommunityDbContext db, ForumViews views, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (ExactEnum.Parse<ForumSection>(query.Section) is not { } section)
            {
                return Error.Validation("Validation.Section", $"The section is one of: {string.Join(", ", Enum.GetNames<ForumSection>())}.");
            }

            if (ExactEnum.Parse<Sort>(query.Sort) is not { } sort)
            {
                return Error.Validation("Validation.Sort", $"The sort is one of: {string.Join(", ", Enum.GetNames<Sort>())}.");
            }

            if (ForumChecks.PageSize(query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var inSection = db.VisibleTopics().Where(t => t.Section == section);
            var others = inSection.Where(t => t.PinnedAt == null);
            var page = sort == Sort.New
                ? await NewAsync(others, query.Cursor, query.PageSize, cancellationToken)
                : await PopularAsync(others, query.Cursor, query.PageSize, cancellationToken);
            if (page.IsFailure)
            {
                return page.Error;
            }

            var pinned = query.Cursor is not null ? [] : await inSection.Where(t => t.PinnedAt != null)
                .OrderByDescending(t => t.PinnedAt).ThenBy(t => t.Id).ToListAsync(cancellationToken);
            return new Response(
                await inSection.CountAsync(cancellationToken),
                await views.CardsAsync([.. pinned, .. page.Value.Topics], cancellationToken),
                page.Value.Next);
        }

        private static async Task<Result<(List<Topic> Topics, string? Next)>> NewAsync(
            IQueryable<Topic> topics, string? cursor, int pageSize, CancellationToken cancellationToken)
        {
            if (cursor is not null)
            {
                if (!Cursor.TryDecodeTime(cursor, out var at, out var last))
                {
                    return CommunityErrors.InvalidCursor;
                }

                topics = topics.Where(t => t.CreatedAt < at || (t.CreatedAt == at && t.Id.CompareTo(last) > 0));
            }

            var rows = await topics.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id).Take(pageSize + 1).ToListAsync(cancellationToken);
            var page = rows.Take(pageSize).ToList();
            return (page, rows.Count > page.Count ? Cursor.Encode(page[^1].CreatedAt, page[^1].Id) : null);
        }

        /// <summary>
        /// All pages count at the moment of the first one, which is in the cursor: new replies do not move topics between the pages. Hiding
        /// or a like taken back still can.
        /// </summary>
        private async Task<Result<(List<Topic> Topics, string? Next)>> PopularAsync(
            IQueryable<Topic> topics, string? cursor, int pageSize, CancellationToken cancellationToken)
        {
            var at = clock.GetUtcNow();
            PopularCursor? last = null;
            if (cursor is not null)
            {
                last = PopularCursor.Parse(cursor);
                if (last is null)
                {
                    return CommunityErrors.InvalidCursor;
                }

                at = last.At;
            }

            var scored = db.Scored(topics, at);
            if (last is not null)
            {
                scored = scored.Where(s => s.Score < last.Score
                    || (s.Score == last.Score && (s.Topic.CreatedAt < last.CreatedAt
                        || (s.Topic.CreatedAt == last.CreatedAt && s.Topic.Id.CompareTo(last.Id) > 0))));
            }

            var rows = await scored
                .OrderByDescending(s => s.Score).ThenByDescending(s => s.Topic.CreatedAt).ThenBy(s => s.Topic.Id)
                .Take(pageSize + 1)
                .ToListAsync(cancellationToken);
            var page = rows.Take(pageSize).ToList();
            return (
                [.. page.Select(s => s.Topic)],
                rows.Count > page.Count ? new PopularCursor(at, page[^1].Score, page[^1].Topic.CreatedAt, page[^1].Topic.Id).ToString() : null);
        }
    }

    /// <param name="At">When the first page was read.</param>
    private sealed record PopularCursor(DateTimeOffset At, int Score, DateTimeOffset CreatedAt, Guid Id)
    {
        public override string ToString() =>
            Cursor.Encode(string.Create(CultureInfo.InvariantCulture, $"{At:O} {Score} {CreatedAt:O}"), Id);

        public static PopularCursor? Parse(string cursor) =>
            Cursor.TryDecode(cursor, out var text, out var id)
            && text.Split(' ') is [var at, var score, var created]
            && TryTime(at, out var readAt)
            && int.TryParse(score, NumberStyles.None, CultureInfo.InvariantCulture, out var points)
            && TryTime(created, out var createdAt)
                ? new PopularCursor(readAt, points, createdAt, id)
                : null;

        private static bool TryTime(string text, out DateTimeOffset time)
        {
            var isTime = DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
            time = time.ToUniversalTime();
            return isTime && time > DateTimeOffset.MinValue + ForumRules.PopularWindow;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ForumRoutes.Topics, async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Reviews, Search, Tactics or About")] string? section = null,
                    [Description("New or Popular")] string sort = nameof(Sort.New),
                    string? cursor = null,
                    int pageSize = ForumChecks.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(section, sort, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
