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
}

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
