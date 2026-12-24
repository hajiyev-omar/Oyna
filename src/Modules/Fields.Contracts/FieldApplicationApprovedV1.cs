namespace Fields.Contracts;

/// <summary>An admin approved a field application: the complex exists. Identity gives the applicant the role Owner.</summary>
/// <param name="Version">Version of the application.</param>
/// <param name="Number">Shown to people as <c>P-{Number}</c>.</param>
public sealed record FieldApplicationApprovedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    int Version,
    Guid ApplicationId,
    long Number,
    Guid ApplicantId,
    Guid ComplexId,
    Guid ApprovedBy);
