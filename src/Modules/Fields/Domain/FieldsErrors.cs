using SharedKernel;

namespace Fields.Domain;

/// <summary>Codes are part of docs/api/fields.yaml and owner.yaml: change them there first.</summary>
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

    public static readonly Error PricesInvalid = Error.Problem(
        "Fields.PricesInvalid", "Cells overlap or are outside the opening hours, or a price is not in whole AZN from 1 to 1000.");

    public static readonly Error NoPrices = Error.Problem("Fields.NoPrices", "A field needs at least one hour with a price.");

    public static readonly Error PricesChanged = Error.Conflict("Fields.PricesChanged", "Somebody has changed the prices. Load them again.");

    public static readonly Error HoursInvalid = Error.Problem(
        "Fields.HoursInvalid", "No open day, a day twice, a time that is not on the half hour, or a night that runs into the next day.");

    public static readonly Error PhotoNotFound = Error.Problem("Fields.PhotoNotFound", "No such photo of this complex. Upload it again.");

    public static readonly Error TooManyUploads = Error.Conflict(
        "Fields.TooManyPhotos", $"{PhotoUpload.MaxUnused} uploaded photos are not used yet. Save the form first.");

    public static readonly Error SettingsChanged = Error.Conflict(
        "Fields.SettingsChanged", "The complex was saved in another tab, or an admin has decided. Load the form again.");

    public static readonly Error ChangeNotFound = Error.NotFound("Fields.ChangeNotFound", "No such change.");

    public static readonly Error ChangeNotWaiting = Error.Conflict(
        "Fields.ChangeNotWaiting", "Another admin has decided, or the owner has replaced or withdrawn the change.");

    public static readonly Error TooManyFields = Error.Conflict("Fields.TooManyFields", $"At most {Field.MaxPerComplex} fields in a complex.");

    public static readonly Error RequestPayloadMismatch = Error.Conflict(
        "Fields.RequestPayloadMismatch", "This request id was used with other data.");

    public static readonly Error FieldHasBookings = Error.Conflict(
        "Fields.FieldHasBookings", "Players have booked the field: its format and roof cannot change now.");

    public static readonly Error FieldChanged = Error.Conflict("Fields.FieldChanged", "Somebody has changed the field. Load it again.");

    public static Error ApplicationIncomplete(IReadOnlyList<string> missing) =>
        Error.Problem("Fields.ApplicationIncomplete", "The application is not complete.").WithDetail("missing", missing);
}
