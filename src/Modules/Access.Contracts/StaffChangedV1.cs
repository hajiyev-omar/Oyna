namespace Access.Contracts;

/// <summary>
/// An owner added or removed a person at a complex. Identity: asks <see cref="IAccessQueries.IsStaffAsync"/> and grants or
/// revokes the role Staff; there is an account for the number afterwards.
/// </summary>
/// <param name="UserId">Null until the person has used the scanner: then only the number is known.</param>
public sealed record StaffChangedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid StaffId,
    string Phone,
    Guid? UserId,
    Guid ChangedBy);
