using SharedKernel;

namespace Fields.Domain;

/// <summary>Codes are part of docs/api/fields.yaml: change them there first.</summary>
internal static class FieldsErrors
{
    public static readonly Error ApplicationNotFound = Error.NotFound("Fields.ApplicationNotFound", "No such application.");

    public static readonly Error ApplicationLocked = Error.Conflict(
        "Fields.ApplicationLocked", "The application is in review or approved.");

    public static readonly Error ApplicationNotSubmitted = Error.Conflict(
        "Fields.ApplicationNotSubmitted", "The application is not waiting for a decision.");

    public static readonly Error FileTooLarge = Error.Problem("Fields.FileTooLarge", "The file is over 10 MB.");

    public static readonly Error FileTypeNotAllowed = Error.Problem(
        "Fields.FileTypeNotAllowed", "Documents: PDF, JPG or PNG. Photos: JPG or PNG.");

    public static readonly Error TooManyPhotos = Error.Conflict(
        "Fields.TooManyPhotos", $"At most {ApplicationFile.MaxPhotos} photos.");

    public static readonly Error FileNotFound = Error.NotFound("Fields.FileNotFound", "No such file.");

    public static readonly Error ComplexNotFound = Error.NotFound("Fields.ComplexNotFound", "No such complex.");

    public static readonly Error FieldNotFound = Error.NotFound("Fields.FieldNotFound", "No such field.");

    public static Error ApplicationIncomplete(IReadOnlyList<string> missing) =>
        Error.Problem("Fields.ApplicationIncomplete", "The application is not complete.").WithDetail("missing", missing);
}
