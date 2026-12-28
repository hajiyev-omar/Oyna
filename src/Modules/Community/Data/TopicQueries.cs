using Community.Domain;
using Microsoft.EntityFrameworkCore;

namespace Community.Data;

internal sealed class ScoredTopic
{
    public Topic Topic { get; init; } = null!;

    public int Score { get; init; }
}

internal static class TopicQueries
{
    /// <summary>Topics for lists and counts.</summary>
    public static IQueryable<Topic> VisibleTopics(this CommunityDbContext db) =>
        db.Topics.AsNoTracking().Where(t => db.Messages.Any(m => m.Id == t.Id && m.HiddenAt == null));

    public static IQueryable<Message> VisibleReplies(this CommunityDbContext db) =>
        db.Messages.AsNoTracking().Where(m => m.Id != m.TopicId && m.HiddenAt == null);

    /// <summary>
    /// The one definition of "popular": different players, without the author, with a visible reply in the 14 days before
    /// <paramref name="at"/>, plus the likes of the first message in these days.
    /// </summary>
    public static IQueryable<ScoredTopic> Scored(this CommunityDbContext db, IQueryable<Topic> topics, DateTimeOffset at)
    {
        var since = at - ForumRules.PopularWindow;
        var replies = db.VisibleReplies().Where(m => m.CreatedAt >= since && m.CreatedAt <= at);
        var likes = db.Likes.Where(l => l.At >= since && l.At <= at);
        return topics.Select(t => new ScoredTopic
        {
            Topic = t,
            Score = replies.Where(m => m.TopicId == t.Id && m.AuthorId != t.AuthorId).Select(m => m.AuthorId).Distinct().Count()
                + likes.Count(l => l.MessageId == t.Id),
        });
    }
}
