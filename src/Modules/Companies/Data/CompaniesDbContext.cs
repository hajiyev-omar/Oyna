using Companies.Domain;
using Microsoft.EntityFrameworkCore;

namespace Companies.Data;

internal sealed class CompaniesDbContext(DbContextOptions<CompaniesDbContext> options) : DbContext(options)
{
    public DbSet<CompanyApplication> Applications => Set<CompanyApplication>();

    public DbSet<ApplicationFile> ApplicationFiles => Set<ApplicationFile>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<CompanyHr> CompanyHr => Set<CompanyHr>();

    public DbSet<AdminAction> AdminActions => Set<AdminAction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(CompaniesModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CompaniesDbContext).Assembly);
    }
}
