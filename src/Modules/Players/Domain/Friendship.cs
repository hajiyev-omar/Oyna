namespace Players.Domain;

internal enum FriendshipStatus
{
    Pending,
    Friends,
}

/// <summary>
/// One row per pair, with the smaller id first: two players who ask each other at the same moment meet on the primary key.
/// Declining and removing delete the row.
/// </summary>
internal sealed class Friendship
{
    public Guid LowId { get; init; }

    public Guid HighId { get; init; }

    public Guid RequestedBy { get; init; }

    public FriendshipStatus Status { get; init; }

    public DateTimeOffset RequestedAt { get; init; }

    public DateTimeOffset? AcceptedAt { get; init; }

    /// <summary>The same order as uuid in PostgreSQL (ck_order checks it).</summary>
    public static (Guid Low, Guid High) Pair(Guid a, Guid b) => a.CompareTo(b) < 0 ? (a, b) : (b, a);

    /// <summary>What the caller sees next to another player.</summary>
    public FriendshipView SeenBy(Guid userId) =>
        Status == FriendshipStatus.Friends ? FriendshipView.Friends
        : RequestedBy == userId ? FriendshipView.RequestSent
        : FriendshipView.RequestReceived;
}

internal enum FriendshipView
{
    None,
    RequestSent,
    RequestReceived,
    Friends,
    Self,
}
