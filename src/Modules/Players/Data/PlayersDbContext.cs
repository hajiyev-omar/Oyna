using Microsoft.EntityFrameworkCore;
using Players.Domain;

namespace Players.Data;

internal sealed class PlayersDbContext(DbContextOptions<PlayersDbContext> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();

    public DbSet<RatingChange> RatingChanges => Set<RatingChange>();

    public DbSet<Friendship> Friendships => Set<Friendship>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PlayersModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlayersDbContext).Assembly);
    }
}
