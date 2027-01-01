using NpgsqlTypes;

namespace Bookings.Domain;

/// <summary>Players of a cancelled match see it.</summary>
internal enum ClosingReason
{
    Repair,
    OwnUse,
    Other,
}

/// <summary>
/// Time of a field that the owner has closed. It is not a booking: bookings that were there can stay, and when one of them is cancelled
/// later, its hour is closed too. Whatever takes an hour asks for closings under the lock of the field.
/// </summary>
internal sealed class Closing
{
    public const int MaxDaysAhead = 180;

    private Closing()
    {
    }

    public Guid Id { get; private set; }

    public Guid FieldId { get; private set; }

    /// <summary>tstzrange <c>[)</c>; bounds are UTC.</summary>
    public NpgsqlRange<DateTime> Period { get; private set; }

    public ClosingReason Reason { get; private set; }

    /// <summary>For the owner side only.</summary>
    public string? Comment { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UndoneAt { get; private set; }

    public Span Time => Span.Of(Period);

    public static Closing Create(
        Guid fieldId, Span time, ClosingReason reason, string? comment, Guid createdBy, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        FieldId = fieldId,
        Period = time.ToRange(),
        Reason = reason,
        Comment = comment,
        CreatedBy = createdBy,
        CreatedAt = now,
    };

    public void Undo(DateTimeOffset now) => UndoneAt = now;
}
