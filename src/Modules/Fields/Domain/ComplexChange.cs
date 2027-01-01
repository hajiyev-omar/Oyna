namespace Fields.Domain;

/// <summary>What players see of a complex and an admin reviews.</summary>
/// <param name="PhotoIds">In order, the first one is the cover.</param>
internal sealed record ComplexLook(
    string Name, string Address, string District, double Latitude, double Longitude, IReadOnlyList<Guid> PhotoIds)
{
    /// <summary>About 10 cm.</summary>
    private const double SamePoint = 0.000001;

    /// <summary>In the order of the screen.</summary>
    public IReadOnlyList<LookPart> DifferencesFrom(ComplexLook other)
    {
        (LookPart Part, bool IsSame)[] parts =
        [
            (LookPart.Name, Name == other.Name),
            (LookPart.Address, Address == other.Address),
            (LookPart.District, District == other.District),
            (LookPart.Location, Math.Abs(Latitude - other.Latitude) < SamePoint && Math.Abs(Longitude - other.Longitude) < SamePoint),
            (LookPart.Photos, PhotoIds.SequenceEqual(other.PhotoIds)),
        ];
        return [.. parts.Where(p => !p.IsSame).Select(p => p.Part)];
    }

    public bool IsSameAs(ComplexLook other) => DifferencesFrom(other).Count == 0;
}

internal enum LookPart
{
    Name,
    Address,
    District,
    Location,
    Photos,
}

internal enum ChangeStatus
{
    Waiting,
    Approved,
    Rejected,

    /// <summary>The owner has sent another one.</summary>
    Replaced,

    /// <summary>The owner has gone back to what players see.</summary>
    Withdrawn,
}

/// <summary>
/// A change of a complex that waits for an admin, as a whole. At most one waits per complex (<c>ux_complex_changes_one_waiting</c>).
/// Its content never changes: the owner sends a new one instead, so an admin decides only about what they have seen. Changed only under
/// the lock of the complex.
/// </summary>
internal sealed class ComplexChange
{
    private ComplexChange()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The order.</summary>
    public long Number { get; private set; }

    public Guid ComplexId { get; private set; }

    public ChangeStatus Status { get; private set; }

    public ComplexLook Old { get; private set; } = null!;

    public ComplexLook New { get; private set; } = null!;

    public DateTimeOffset SentAt { get; private set; }

    /// <summary>When it stopped waiting, for any reason.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Of an approval or a rejection.</summary>
    public Guid? DecidedBy { get; private set; }

    public string? Reason { get; private set; }

    public IReadOnlyList<LookPart> Changed => New.DifferencesFrom(Old);

    public static ComplexChange Send(Guid id, Guid complexId, ComplexLook old, ComplexLook @new, DateTimeOffset now) => new()
    {
        Id = id,
        ComplexId = complexId,
        Status = ChangeStatus.Waiting,
        Old = old,
        New = @new,
        SentAt = now,
    };

    public void Approve(Guid adminId, DateTimeOffset now) => Close(ChangeStatus.Approved, now, adminId);

    public void Reject(Guid adminId, string reason, DateTimeOffset now)
    {
        Close(ChangeStatus.Rejected, now, adminId);
        Reason = reason;
    }

    public void Replace(DateTimeOffset now) => Close(ChangeStatus.Replaced, now);

    public void Withdraw(DateTimeOffset now) => Close(ChangeStatus.Withdrawn, now);

    private void Close(ChangeStatus status, DateTimeOffset now, Guid? adminId = null) =>
        (Status, ClosedAt, DecidedBy) = (status, now, adminId);
}

/// <summary>A photo that the owner has uploaded and no player sees yet. With an approval it becomes a <see cref="ComplexPhoto"/> with the same id.</summary>
internal sealed class PhotoUpload
{
    /// <summary>Not counting those of the waiting change.</summary>
    public const int MaxUnused = 20;

    public Guid Id { get; init; }

    public Guid ComplexId { get; init; }

    public string StorageKey { get; init; } = null!;

    public string ContentType { get; init; } = null!;

    public DateTimeOffset UploadedAt { get; init; }
}
