using Settings.Contracts;
using Settings.Data;

namespace Settings.Facade;

internal sealed class SettingsQueries(SettingsDbContext db) : ISettingsQueries
{
    public async Task<PlatformSettings> GetCurrentAsync(CancellationToken cancellationToken) =>
        (await db.CurrentAsync(cancellationToken)).ToValues();
}
