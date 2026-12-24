using Microsoft.EntityFrameworkCore;
using Teams.Domain;

namespace Teams.Data;

internal sealed class TeamsDbContext(DbContextOptions<TeamsDbContext> options) : DbContext(options)
{
    public DbSet<Team> Teams => Set<Team>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<OpenJoin> OpenJoins => Set<OpenJoin>();

    public DbSet<RatingChange> RatingChanges => Set<RatingChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TeamsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TeamsDbContext).Assembly);
    }
}
