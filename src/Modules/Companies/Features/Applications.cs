using Common.Identity;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features;

internal sealed record CompanyFileDto(
    Guid Id, string Kind, string Name, string ContentType, int SizeBytes, DateTimeOffset UploadedAt)
{
    public static CompanyFileDto Of(ApplicationFile file) =>
        new(file.Id, file.Kind.ToString(), file.Name, file.ContentType, file.SizeBytes, file.UploadedAt);
}

internal sealed record CompanyDecisionDto(bool Approved, DateTimeOffset At, string? Reason, string? Message);

/// <summary>The body of docs/api/companies.yaml <c>Application</c>, the same for the applicant and the admin.</summary>
internal sealed record CompanyApplicationDto(
    Guid Id,
    long Number,
    string Status,
    Guid ApplicantId,
    CompanyForm Form,
    IReadOnlyList<CompanyFileDto> Documents,
    DateTimeOffset CreatedAt,
    DateTimeOffset SavedAt,
    DateTimeOffset? SubmittedAt,
    CompanyDecisionDto? Decision,
    Guid? CompanyId)
{
    public static async Task<CompanyApplicationDto> LoadAsync(
        CompaniesDbContext db, CompanyApplication application, CancellationToken cancellationToken)
    {
        var files = await db.ApplicationFiles.AsNoTracking()
            .Where(f => f.ApplicationId == application.Id)
            .OrderBy(f => f.Kind)
            .ToListAsync(cancellationToken);

        return new CompanyApplicationDto(
            application.Id,
            application.Number,
            application.Status.ToString(),
            application.ApplicantId,
            application.Form,
            [.. files.Select(CompanyFileDto.Of)],
            application.CreatedAt,
            application.SavedAt,
            application.SubmittedAt,
            application.DecidedAt is { } at
                ? new CompanyDecisionDto(
                    application.RejectReason is null, at, application.RejectReason?.ToString(), application.RejectMessage)
                : null,
            application.CompanyId);
    }
}

/// <summary>Row lock on an application: a file, a submission and a decision cannot pass each other.</summary>
internal static class ApplicationLock
{
    public static async Task<CompanyApplication?> OfUserAsync(
        CompaniesDbContext db, Guid applicantId, CancellationToken cancellationToken) =>
        (await db.Applications
            .FromSql($"SELECT *, xmin FROM companies.applications WHERE applicant_id = {applicantId} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();

    public static async Task<CompanyApplication?> ByIdAsync(
        CompaniesDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await db.Applications.FromSql($"SELECT *, xmin FROM companies.applications WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
}

internal static class DocumentKinds
{
    public static readonly Error Unknown = Error.Validation("Validation.Kind", $"The kind is {FileKind.Registration}.");

    /// <summary>Exact names only: Enum.Parse would also take numbers.</summary>
    public static FileKind? Parse(string kind) => kind == nameof(FileKind.Registration) ? FileKind.Registration : null;
}

internal static class CompanyRoutes
{
    public const string Mine = "company-applications/mine";

    /// <summary>Any signed-in user: an applicant is still a Player.</summary>
    public static RouteHandlerBuilder ForApplicants(this RouteHandlerBuilder route) =>
        route.WithTags("Company applications")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized);

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: companies")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
}
