namespace Access.Domain;

/// <summary>The player had a place in a match that was scanned and did not enter.</summary>
internal sealed class NoShow
{
    public Guid MatchId { get; init; }

    public Guid PlayerId { get; init; }

    public DateTimeOffset StartsAt { get; init; }

    public DateTimeOffset RecordedAt { get; init; }

    /// <summary>An entry that was made without internet came later.</summary>
    public DateTimeOffset? VoidedAt { get; init; }

    /// <summary>The event of the block this one counted for. It does not count again.</summary>
    public Guid? BlockId { get; init; }
}
