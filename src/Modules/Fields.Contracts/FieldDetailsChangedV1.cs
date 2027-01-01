namespace Fields.Contracts;

/// <summary>
/// A field has another name, or its complex another name, address or point. It only says that it is time to ask <see cref="IFieldsQueries"/>.
/// One message per field.
/// </summary>
/// <param name="Version">Of the settings of the field, or of the complex when the complex has changed.</param>
public sealed record FieldDetailsChangedV1(Guid EventId, DateTimeOffset OccurredAt, int Version, Guid ComplexId, Guid FieldId);
