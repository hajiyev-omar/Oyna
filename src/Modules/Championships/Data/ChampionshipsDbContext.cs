using Championships.Domain;
using Common.Data;
using Microsoft.EntityFrameworkCore;

namespace Championships.Data;

internal sealed class ChampionshipsDbContext(DbContextOptions<ChampionshipsDbContext> options) : DbContext(options)
{
    public DbSet<Championship> Championships => Set<Championship>();

    public DbSet<Application> Applications => Set<Application>();

    public DbSet<SquadPlayer> SquadPlayers => Set<SquadPlayer>();

    public DbSet<Game> Games => Set<Game>();

    public DbSet<TeamTime> TeamTimes => Set<TeamTime>();

    public DbSet<AdminAction> AdminActions => Set<AdminAction>();

    public DbSet<IdempotentRequest> Requests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(ChampionshipsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChampionshipsDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new IdempotentRequestConfiguration());
    }
}
