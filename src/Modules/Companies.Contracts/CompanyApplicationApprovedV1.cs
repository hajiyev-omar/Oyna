namespace Companies.Contracts;

/// <summary>An admin approved a company application: the company exists. Identity gives the applicant the role CompanyHr.</summary>
/// <param name="Version">Version of the application.</param>
/// <param name="Number">Shown to people as <c>C-{Number}</c>.</param>
public sealed record CompanyApplicationApprovedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    int Version,
    Guid ApplicationId,
    long Number,
    Guid ApplicantId,
    Guid CompanyId,
    Guid ApprovedBy);
