using Common.Identity;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Fields.Features;

internal sealed record FileDto(
    Guid Id, string Kind, string Name, string ContentType, int SizeBytes, DateTimeOffset UploadedAt)
{
    public static FileDto Of(ApplicationFile file) =>
        new(file.Id, file.Kind.ToString(), file.Name, file.ContentType, file.SizeBytes, file.UploadedAt);
}

internal sealed record DecisionDto(bool Approved, DateTimeOffset At, string? Reason, string? Message);

/// <summary>The body of docs/api/fields.yaml <c>Application</c>, the same for the applicant and the admin.</summary>
internal sealed record ApplicationDto(
    Guid Id,
    long Number,
    string Status,
    Guid ApplicantId,
    ApplicationForm Form,
    IReadOnlyList<FileDto> Documents,
    IReadOnlyList<FileDto> Photos,
    DateTimeOffset CreatedAt,
    DateTimeOffset SavedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? ContractAcceptedAt,
    DecisionDto? Decision,
    Guid? ComplexId)
{
    public static async Task<ApplicationDto> LoadAsync(
        FieldsDbContext db, FieldApplication application, CancellationToken cancellationToken)
    {
        var files = await db.ApplicationFiles.AsNoTracking()
            .Where(f => f.ApplicationId == application.Id)
            .OrderBy(f => f.UploadedAt).ThenBy(f => f.Id)
            .ToListAsync(cancellationToken);

        return new ApplicationDto(
            application.Id,
            application.Number,
            application.Status.ToString(),
            application.ApplicantId,
            application.Form,
            [.. files.Where(f => f.Kind != FileKind.Photo).OrderBy(f => f.Kind).Select(FileDto.Of)],
            [.. files.Where(f => f.Kind == FileKind.Photo).Select(FileDto.Of)],
            application.CreatedAt,
            application.SavedAt,
            application.SubmittedAt,
            application.ContractAcceptedAt,
            application.DecidedAt is { } at
                ? new DecisionDto(
                    application.RejectReason is null, at, application.RejectReason?.ToString(), application.RejectMessage)
                : null,
            application.ComplexId);
    }
}

/// <summary>Row lock on an application: a file, a submission and a decision cannot pass each other.</summary>
internal static class ApplicationLock
{
    /// <summary>The user's latest application.</summary>
    public static async Task<FieldApplication?> LatestOfAsync(
        FieldsDbContext db, Guid applicantId, CancellationToken cancellationToken) =>
        (await db.Applications.FromSql($"""
                SELECT *, xmin FROM fields.applications
                WHERE applicant_id = {applicantId} ORDER BY number DESC LIMIT 1 FOR UPDATE
                """)
            .ToListAsync(cancellationToken)).SingleOrDefault();

    public static async Task<FieldApplication?> ByIdAsync(FieldsDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await db.Applications.FromSql($"SELECT *, xmin FROM fields.applications WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
}

internal static class ComplexLock
{
    public static async Task<Complex?> ByIdAsync(FieldsDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await db.Complexes.FromSql($"SELECT *, xmin FROM fields.complexes WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
}

internal static class FieldRoutes
{
    public const string Mine = "field-applications/mine";

    /// <summary>Any signed-in user: an applicant is still a Player.</summary>
    public static RouteHandlerBuilder ForApplicants(this RouteHandlerBuilder route) =>
        route.WithTags("Field applications")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized);

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: fields")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
}
