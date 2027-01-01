namespace Fields.Contracts;

/// <summary>
/// Read-only facade of Fields for other modules. Bookings asks it for the price of a slot at hold time
/// and copies the answer into the booking: a decision about money never reads a local copy (CLAUDE.md, rule 3).
/// </summary>
public interface IFieldsQueries
{
    /// <summary>
    /// Checks a period against the field's opening hours, price grid and the last day of the search, and prices it. A field that is switched
    /// off looks like none. Final only under the lock of the field: whoever changes the hours or the switch holds it.
    /// </summary>
    Task<FieldSlotQuote> GetSlotQuoteAsync(
        Guid fieldId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        CancellationToken cancellationToken);

    /// <summary>What a match copies to show the field later, also when the complex is hidden. Null when there is no such field.</summary>
    Task<FieldCard?> GetFieldCardAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>By name, hidden ones too: their staff still let in the players of matches that were made before.</summary>
    Task<IReadOnlyList<ComplexCard>> GetComplexesOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>By name, hidden ones too.</summary>
    Task<IReadOnlyList<ComplexCard>> GetComplexesAsync(IReadOnlyCollection<Guid> complexIds, CancellationToken cancellationToken);

    /// <summary>By name, all that players can find now: without those an admin has hidden.</summary>
    Task<IReadOnlyList<ComplexCard>> GetVisibleComplexesAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// When no field of this format is free in a complex for an hour or longer, on the working days from <paramref name="from"/> to
    /// <paramref name="to"/>. Without the past and only as far ahead as slots can be held. A hint: nothing is reserved.
    /// </summary>
    Task<ComplexLoad> GetLoadAsync(
        IReadOnlyCollection<Guid> complexIds, string format, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// The opening hours of a complex and its hours that are not for sale, for the calendar and the numbers of the owner. Hidden ones too.
    /// Past days as they were. Null when there is no such complex.
    /// </summary>
    Task<ComplexSchedule?> GetScheduleAsync(Guid complexId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The working day at this moment: the night after midnight belongs to the day before. The complex exists.</summary>
    Task<DateOnly> GetWorkingDayAsync(Guid complexId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// The same time of <paramref name="weeks"/> weeks, for an own booking of the owner: an hour without a price is open too, and so is a
    /// hidden complex. Null when there is no such field.
    /// </summary>
    Task<WeeklySlots?> GetWeeklySlotsAsync(
        Guid fieldId, DateTimeOffset startsAt, int minutes, int weeks, CancellationToken cancellationToken);

    /// <summary>The numbers of the admin dashboard.</summary>
    Task<FieldStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <param name="CheckedUntil">The last working day that was looked at. Null when there was none.</param>
/// <param name="Complexes">By name. Complexes that do not exist are absent.</param>
public sealed record ComplexLoad(DateOnly? CheckedUntil, IReadOnlyList<LoadedComplex> Complexes);

/// <param name="HasField">False: no field of this format at all, so no periods either.</param>
public sealed record LoadedComplex(Guid Id, string Name, bool IsHidden, bool HasField, IReadOnlyList<FullPeriod> Periods);

/// <param name="Day">The working day: 01:00 in the night belongs to the day before.</param>
public sealed record FullPeriod(DateOnly Day, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <param name="Active">Fields of the complexes that are not hidden.</param>
/// <param name="ActiveBefore">At the same day and time of the month before.</param>
/// <param name="WaitingApplications">Sent and not decided.</param>
/// <param name="WaitingChanges">Changes of complexes that wait for an admin.</param>
public sealed record FieldStats(int Active, int ActiveBefore, int WaitingApplications, int WaitingChanges = 0);

/// <param name="Fields">By name.</param>
public sealed record ComplexCard(Guid Id, string Name, string Address, IReadOnlyList<ComplexField> Fields);

/// <param name="Format">5x5, 6x6, 7x7, 8x8 or 11x11.</param>
/// <param name="Position">In the order the owner gave them.</param>
/// <param name="IsActive">False: the owner has switched it off.</param>
public sealed record ComplexField(Guid Id, string Name, string Format, int Position, bool IsActive = true);

/// <param name="Days">One after another, without gaps between them.</param>
/// <param name="Fields">In the order of the complex.</param>
/// <param name="ExactSince">Days before are counted with the oldest known hours, prices and switches.</param>
public sealed record ComplexSchedule(
    Guid Id, string Name, string TimeZone, IReadOnlyList<ScheduleDay> Days, IReadOnlyList<ScheduleField> Fields, DateOnly ExactSince);

/// <summary>A working day. What starts from <paramref name="From"/> until before <paramref name="To"/> belongs to it.</summary>
/// <param name="OpensAt">Null, as <paramref name="ClosesAt"/>, when the complex is closed on this day.</param>
public sealed record ScheduleDay(
    DateOnly Date, DateTimeOffset From, DateTimeOffset To, DateTimeOffset? OpensAt, DateTimeOffset? ClosesAt);

/// <param name="NotForSale">Open hours without a price, by time; all of them while the field is switched off or not there yet.</param>
/// <param name="IsActive">Now.</param>
public sealed record ScheduleField(Guid Id, string Name, string Format, IReadOnlyList<SchedulePeriod> NotForSale, bool IsActive);

public sealed record SchedulePeriod(DateOnly Day, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <param name="IsActive">False: the field is switched off and takes no booking at all.</param>
public sealed record WeeklySlots(Guid OwnerId, IReadOnlyList<WeeklySlot> Slots, bool IsActive = true);

/// <param name="PriceMinor">By the price grid; null when an hour of it has no price or the slot is not open.</param>
public sealed record WeeklySlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsOpen, long? PriceMinor);

/// <param name="Format">5x5, 6x6, 7x7, 8x8 or 11x11.</param>
public sealed record FieldCard(
    Guid ComplexId,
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

    /// <summary>After the last working day that the search shows.</summary>
    TooFarAhead,
}
