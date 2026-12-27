namespace Community.Domain;

internal enum ForumSection
{
    /// <summary>About complexes, only by players who have played there.</summary>
    Reviews,
    Search,
    Tactics,
    About,
}

/// <summary>
/// The title and where it belongs. The text is the first <see cref="Message"/>, which has the id of the topic: likes, complaints and hiding
/// are the same for a topic and a reply, and a topic is hidden when its first message is.
/// </summary>
internal sealed class Topic
{
    public Guid Id { get; init; }

    public ForumSection Section { get; init; }

    public string Title { get; init; } = null!;

    /// <summary>Null only for an official one.</summary>
    public Guid? AuthorId { get; init; }

    /// <summary>By the platform. Only the seed step makes them.</summary>
    public bool IsOfficial { get; init; }

    /// <summary>For a review.</summary>
    public Guid? ComplexId { get; init; }

    /// <summary>As it was when the topic was written.</summary>
    public string? ComplexName { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Stays when the topic is hidden: it is pinned again when it is shown again.</summary>
    public DateTimeOffset? PinnedAt { get; set; }
}

/// <summary>The first message of a topic or a reply. The text never changes.</summary>
internal sealed class Message
{
    /// <summary>The id of the topic for its first message.</summary>
    public Guid Id { get; init; }

    public Guid TopicId { get; init; }

    /// <summary>Null only for the first message of an official topic.</summary>
    public Guid? AuthorId { get; init; }

    public string Text { get; init; } = null!;

    /// <summary>"Cavab" quotes a message of the same topic. There are no replies under replies.</summary>
    public Guid? QuotedId { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Set by a decision of an admin. Players do not get the text while it is set.</summary>
    public DateTimeOffset? HiddenAt { get; set; }

    public bool IsHidden => HiddenAt is not null;

    public bool IsFirst => Id == TopicId;
}

internal sealed class Like
{
    public Guid MessageId { get; init; }

    public Guid PlayerId { get; init; }

    public DateTimeOffset At { get; init; }
}
