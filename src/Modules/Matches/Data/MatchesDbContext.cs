using Common.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;

namespace Matches.Data;

internal sealed class MatchesDbContext(DbContextOptions<MatchesDbContext> options) : DbContext(options)
{
    public DbSet<Match> Matches => Set<Match>();

    public DbSet<Seat> Seats => Set<Seat>();

    public DbSet<OpenJoin> OpenJoins => Set<OpenJoin>();

    public DbSet<MatchResult> Results => Set<MatchResult>();

    public DbSet<ScoreReport> ScoreReports => Set<ScoreReport>();

    public DbSet<Dispute> Disputes => Set<Dispute>();

    public DbSet<DisputeFile> DisputeFiles => Set<DisputeFile>();

    public DbSet<DisputeAnswer> DisputeAnswers => Set<DisputeAnswer>();

    public DbSet<AdminAction> AdminActions => Set<AdminAction>();

    public DbSet<IdempotentRequest> Requests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(MatchesModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MatchesDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new IdempotentRequestConfiguration());
    }
}
