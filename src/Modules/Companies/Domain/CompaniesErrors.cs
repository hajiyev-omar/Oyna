using SharedKernel;

namespace Companies.Domain;

/// <summary>Codes are part of docs/api/companies.yaml: change them there first.</summary>
internal static class CompaniesErrors
{
    public static readonly Error ApplicationNotFound = Error.NotFound("Companies.ApplicationNotFound", "No such application.");

    public static readonly Error ApplicationLocked = Error.Conflict(
        "Companies.ApplicationLocked", "The application is in review or approved.");

    public static readonly Error ApplicationNotSubmitted = Error.Conflict(
        "Companies.ApplicationNotSubmitted", "The application is not waiting for a decision.");

    public static readonly Error VoenTaken = Error.Conflict("Companies.VoenTaken", "A company with this VÖEN exists.");

    public static readonly Error DomainTaken = Error.Conflict(
        "Companies.DomainTaken", "A company with this email domain exists.");

    public static readonly Error FileTooLarge = Error.Problem("Companies.FileTooLarge", "The file is over 10 MB.");

    public static readonly Error FileTypeNotAllowed = Error.Problem("Companies.FileTypeNotAllowed", "The document is a PDF.");

    public static readonly Error FileNotFound = Error.NotFound("Companies.FileNotFound", "No such file.");

    public static Error ApplicationIncomplete(IReadOnlyList<string> missing) =>
        Error.Problem("Companies.ApplicationIncomplete", "The application is not complete.").WithDetail("missing", missing);
}
