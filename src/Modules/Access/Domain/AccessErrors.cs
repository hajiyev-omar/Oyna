using SharedKernel;

namespace Access.Domain;

/// <summary>Codes are part of docs/api/access.yaml: change them there first.</summary>
internal static class AccessErrors
{
    public static readonly Error ComplexNotFound = Error.NotFound("Access.ComplexNotFound", "No such complex of yours.");

    public static readonly Error StaffNotFound = Error.NotFound("Access.StaffNotFound", "No such person at your complexes.");

    public static readonly Error AlreadyStaff = Error.Conflict(
        "Access.AlreadyStaff", "This number works at the complex with another name or role.");
}
