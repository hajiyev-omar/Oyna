using Bookings.Domain;
using Common.Data;
using Microsoft.EntityFrameworkCore;

namespace Bookings.Data;

internal sealed class BookingsDbContext(DbContextOptions<BookingsDbContext> options) : DbContext(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();

    public DbSet<IdempotentRequest> Requests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(BookingsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingsDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new IdempotentRequestConfiguration());
    }
}
