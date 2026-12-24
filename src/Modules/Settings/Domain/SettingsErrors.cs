using SharedKernel;

namespace Settings.Domain;

internal static class SettingsErrors
{
    public static readonly Error VersionConflict = Error.Conflict(
        "Settings.VersionConflict", "Another admin has changed the settings. Read them again.");
}
