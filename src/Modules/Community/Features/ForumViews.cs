using Common.Data;
using Community.Data;
using Community.Domain;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

internal sealed record TopicCard(
    Guid Id,
    string Section,
    string Title,
    AuthorView? Author,
    bool IsOfficial,
    bool IsPinned,
    DateTimeOffset CreatedAt,
    int Replies,
    int Likes);

internal sealed record QuoteView(Guid MessageId, string? Author, string? Text, bool IsHidden);

/// <summary>A message as players see it. A hidden one has only its id and its place: this is the only way of a text to a player.</summary>
internal sealed record MessageView(
    Guid Id,
    AuthorView? Author,
    bool IsOfficial,
    bool IsTopicAuthor,
    string? Text,
    bool IsHidden,
    QuoteView? Quote,
    int Likes,
    bool IsLiked,
    bool IsMine,
    bool HasComplained,
    DateTimeOffset CreatedAt);

internal sealed record TopicView(
    Guid Id,
    string Section,
    string? Title,
    ComplexView? Complex,
    bool IsPinned,
    bool IsHidden,
    int ReplyCount,
    MessageView First,
    IReadOnlyList<MessageView> Replies,
    string? NextCursor,
    DateTimeOffset? WritingBannedUntil,
    DateTimeOffset ServerTime);

/// <summary>What players read.</summary>
internal sealed class ForumViews(CommunityDbContext db, ForumStore store, IPlayersQueries players, TimeProvider clock)
{
    private sealed record Row(Message Message, Guid? TopicAuthorId, int Likes, bool IsLiked, bool HasComplained, Message? Quoted);

    /// <summary>In the same order. The topics are visible: hidden ones are in no list.</summary>
    public async Task<IReadOnlyList<TopicCard>> CardsAsync(IReadOnlyList<Topic> topics, CancellationToken cancellationToken)
    {
        var ids = topics.Select(t => t.Id).ToList();
        var replies = await db.VisibleReplies().Where(m => ids.Contains(m.TopicId))
            .GroupBy(m => m.TopicId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        var likes = await db.Likes.Where(l => ids.Contains(l.MessageId))
            .GroupBy(l => l.MessageId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        var authors = await players.GetSummariesAsync([.. topics.Select(t => t.AuthorId).OfType<Guid>().Distinct()], cancellationToken);
        return
        [
            .. topics.Select(t => new TopicCard(
                t.Id, t.Section.ToString(), t.Title, AuthorView.Of(t.AuthorId, authors), t.IsOfficial, t.PinnedAt is not null, t.CreatedAt,
                replies.GetValueOrDefault(t.Id), likes.GetValueOrDefault(t.Id))),
        ];
    }

    /// <summary>With one page of replies, the oldest first. A hidden topic too, without its title.</summary>
    public async Task<Result<TopicView>> TopicAsync(
        Guid id, Guid userId, string? cursor, int pageSize, CancellationToken cancellationToken)
    {
        if (ForumChecks.PageSize(pageSize) is { } invalid)
        {
            return invalid;
        }

        var replies = db.Messages.AsNoTracking().Where(m => m.TopicId == id && m.Id != id);
        if (cursor is not null)
        {
            if (!Cursor.TryDecodeTime(cursor, out var at, out var last))
            {
                return CommunityErrors.InvalidCursor;
            }

            replies = replies.Where(m => m.CreatedAt > at || (m.CreatedAt == at && m.Id.CompareTo(last) > 0));
        }

        if (await db.Topics.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, cancellationToken) is not { } topic)
        {
            return CommunityErrors.TopicNotFound;
        }

        var rows = await RowsAsync(
            replies.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(pageSize + 1), userId, cancellationToken);
        var page = rows.Take(pageSize).ToList();
        var first = await RowsAsync(db.Messages.AsNoTracking().Where(m => m.Id == id), userId, cancellationToken);
        var views = await ViewsAsync([.. first, .. page], userId, cancellationToken);
        var now = clock.GetUtcNow();
        return new TopicView(
            topic.Id,
            topic.Section.ToString(),
            views[0].IsHidden ? null : topic.Title,
            ComplexView.Of(topic),
            topic.PinnedAt is not null,
            views[0].IsHidden,
            await db.VisibleReplies().CountAsync(m => m.TopicId == id, cancellationToken),
            views[0],
            [.. views.Skip(1)],
            rows.Count > page.Count ? Cursor.Encode(page[^1].Message.CreatedAt, page[^1].Message.Id) : null,
            await store.BannedUntilAsync(userId, now, cancellationToken),
            now);
    }

    /// <summary>The message exists.</summary>
    public async Task<MessageView> MessageAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        (await ViewsAsync(
            await RowsAsync(db.Messages.AsNoTracking().Where(m => m.Id == id), userId, cancellationToken), userId, cancellationToken))[0];

    private Task<List<Row>> RowsAsync(IQueryable<Message> messages, Guid userId, CancellationToken cancellationToken) =>
        messages.Select(m => new Row(
                m,
                db.Topics.Where(t => t.Id == m.TopicId).Select(t => t.AuthorId).Single(),
                db.Likes.Count(l => l.MessageId == m.Id),
                db.Likes.Any(l => l.MessageId == m.Id && l.PlayerId == userId),
                db.Complaints.Any(c => c.MessageId == m.Id && c.PlayerId == userId),
                db.Messages.SingleOrDefault(q => q.Id == m.QuotedId)))
            .ToListAsync(cancellationToken);

    private async Task<List<MessageView>> ViewsAsync(IReadOnlyList<Row> rows, Guid userId, CancellationToken cancellationToken)
    {
        var ids = rows.SelectMany(r => new[] { r.Message.AuthorId, r.Quoted?.AuthorId }).OfType<Guid>().Distinct().ToList();
        var authors = await players.GetSummariesAsync(ids, cancellationToken);
        return [.. rows.Select(r => Of(r, userId, authors))];
    }

    private static MessageView Of(Row row, Guid userId, IReadOnlyDictionary<Guid, PlayerSummary> authors)
    {
        var message = row.Message;
        if (message.IsHidden)
        {
            return new MessageView(
                message.Id, Author: null, IsOfficial: false, IsTopicAuthor: false, Text: null, IsHidden: true, Quote: null, Likes: 0,
                IsLiked: false, IsMine: false, HasComplained: false, message.CreatedAt);
        }

        var quote = row.Quoted switch
        {
            null => null,
            { IsHidden: true } hidden => new QuoteView(hidden.Id, Author: null, Text: null, IsHidden: true),
            var quoted => new QuoteView(
                quoted.Id, AuthorView.Of(quoted.AuthorId, authors)?.Name, ForumRules.Quote(quoted.Text), IsHidden: false),
        };
        return new MessageView(
            message.Id,
            AuthorView.Of(message.AuthorId, authors),
            message.AuthorId is null,
            message.AuthorId is not null && message.AuthorId == row.TopicAuthorId,
            message.Text,
            IsHidden: false,
            quote,
            row.Likes,
            row.IsLiked,
            message.AuthorId == userId,
            row.HasComplained,
            message.CreatedAt);
    }
}
