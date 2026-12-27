using Common.Data;
using Community.Domain;
using Microsoft.EntityFrameworkCore;

namespace Community.Data;

internal sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options) : DbContext(options)
{
    public DbSet<Topic> Topics => Set<Topic>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<Like> Likes => Set<Like>();

    public DbSet<Complaint> Complaints => Set<Complaint>();

    public DbSet<WritingBan> WritingBans => Set<WritingBan>();

    public DbSet<AdminAction> AdminActions => Set<AdminAction>();

    public DbSet<IdempotentRequest> Requests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(CommunityModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommunityDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new IdempotentRequestConfiguration());
    }
}
