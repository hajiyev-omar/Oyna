namespace Fields.Contracts;

/// <summary>
/// Read-only facade of Fields for other modules. Bookings asks it for the price of a slot at hold time
/// and copies the answer into the booking: a decision about money never reads a local copy (CLAUDE.md, rule 3).
/// </summary>
public interface IFieldsQueries
{
    /// <summary>Checks a period against the field's opening hours and price grid and prices it.</summary>
    Task<FieldSlotQuote> GetSlotQuoteAsync(
        Guid fieldId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        CancellationToken cancellationToken);

    /// <summary>What a match copies to show the field later, also when the complex is hidden. Null when there is no such field.</summary>
    Task<FieldCard?> GetFieldCardAsync(Guid fieldId, CancellationToken cancellationToken);
}

/// <param name="Format">5x5, 6x6, 7x7, 8x8 or 11x11.</param>
public sealed record FieldCard(
    string Name,
    string ComplexName,
    string Address,
    string District,
    double Latitude,
    double Longitude,
    string Format,
    bool Indoor);

/// <param name="Status">When not <see cref="SlotQuoteStatus.Available"/>, the other fields carry no meaning.</param>
/// <param name="OwnerId">Owner of the field's complex.</param>
/// <param name="PriceMinor">Price of the whole period in qəpik.</param>
public sealed record FieldSlotQuote(SlotQuoteStatus Status, Guid OwnerId, long PriceMinor);

public enum SlotQuoteStatus
{
    Available,
    FieldNotFound,
    OutsideOpeningHours,
    InvalidPeriod,
}
