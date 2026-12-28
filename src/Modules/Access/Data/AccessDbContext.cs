using Access.Domain;
using Common.Data;
using Microsoft.EntityFrameworkCore;

namespace Access.Data;

internal sealed class AccessDbContext(DbContextOptions<AccessDbContext> options) : DbContext(options)
{
    public DbSet<StaffMember> Staff => Set<StaffMember>();

    public DbSet<StaffAction> StaffActions => Set<StaffAction>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<CheckIn> CheckIns => Set<CheckIn>();

    public DbSet<NoShow> NoShows => Set<NoShow>();

    public DbSet<IdempotentRequest> Requests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AccessModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccessDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new IdempotentRequestConfiguration());
    }
}
