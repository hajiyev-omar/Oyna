namespace Fields.Domain;

/// <summary>What the owner says about a field, in the application and on O-09.</summary>
internal sealed record FieldLook(string Name, string Format, string Surface, bool Indoor, int? LengthMeters, int? WidthMeters)
{
    public static FieldLook Of(FieldForm form) =>
        new(form.Name!, form.Format!, form.Surface!, form.Indoor, form.LengthMeters, form.WidthMeters);

    /// <summary>Players have chosen by these, and the format sets the places of a match.</summary>
    public bool PlaysLike(FieldLook other) => (Format, Indoor) == (other.Format, other.Indoor);
}

/// <summary>Never deleted: bookings, matches and logs point to it. Changed only under the lock of its complex.</summary>
internal sealed class Field
{
    public const int MaxPerComplex = 20;

    private Field()
    {
    }

    public Guid Id { get; private set; }

    public Guid ComplexId { get; private set; }

    public int Position { get; private set; }

    public string Name { get; private set; } = null!;

    public string Format { get; private set; } = null!;

    public string Surface { get; private set; } = null!;

    public bool Indoor { get; private set; }

    public int? LengthMeters { get; private set; }

    public int? WidthMeters { get; private set; }

    /// <summary>False: takes no new bookings and is not shown to players. What is booked stays.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Guards the form of O-09.</summary>
    public int Version { get; private set; }

    /// <summary>Grows with every saved change of the prices: a form that was opened before cannot overwrite it.</summary>
    public int PricesVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Of the owner who added it in the app: a repeat finds the same field (rule 6). Null from an application.</summary>
    public Guid? RequestId { get; private set; }

    public byte[]? RequestHash { get; private set; }

    /// <summary>Also prices of hours that are closed now, see <see cref="PriceGrid.InHours"/>.</summary>
    public List<HourPrice> Prices { get; private set; } = [];

    public FieldLook Look => new(Name, Format, Surface, Indoor, LengthMeters, WidthMeters);

    public static Field Create(
        Guid id, Guid complexId, int position, FieldLook look, DateTimeOffset now, Guid? requestId = null, byte[]? requestHash = null)
    {
        var field = new Field
        {
            Id = id,
            ComplexId = complexId,
            Position = position,
            IsActive = true,
            CreatedAt = now,
            RequestId = requestId,
            RequestHash = requestHash,
        };
        field.Set(look);
        return field;
    }

    public void Change(FieldLook look, bool isActive)
    {
        Set(look);
        IsActive = isActive;
        Version++;
    }

    private void Set(FieldLook look) => (Name, Format, Surface, Indoor, LengthMeters, WidthMeters) =
        (look.Name, look.Format, look.Surface, look.Indoor, look.LengthMeters, look.WidthMeters);
}
