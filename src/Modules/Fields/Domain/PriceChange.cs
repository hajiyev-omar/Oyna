namespace Fields.Domain;

/// <summary>Append-only: who changed the prices of a field, with both grids. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class PriceChange
{
    public Guid Id { get; init; }

    /// <summary>The order.</summary>
    public long Number { get; init; }

    public Guid FieldId { get; init; }

    public Guid ChangedBy { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>JSON of the hours with a price, kept ones of closed hours too.</summary>
    public string Before { get; init; } = null!;

    public string After { get; init; } = null!;
}
