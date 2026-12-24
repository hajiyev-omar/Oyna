using Microsoft.EntityFrameworkCore;
using Settings.Domain;

namespace Settings.Data;

internal sealed class SettingsDbContext(DbContextOptions<SettingsDbContext> options) : DbContext(options)
{
    public DbSet<SettingsVersion> Versions => Set<SettingsVersion>();

    public Task<SettingsVersion> CurrentAsync(CancellationToken cancellationToken) =>
        Versions.AsNoTracking().OrderByDescending(v => v.Version).FirstAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SettingsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SettingsDbContext).Assembly);
    }
}
