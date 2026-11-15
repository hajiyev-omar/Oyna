using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Api.Database;

/// <summary>Design-time only (dotnet ef). Reads ConnectionStrings__Database; no credentials are embedded.</summary>
internal sealed class BootstrapDbContextFactory : IDesignTimeDbContextFactory<BootstrapDbContext>
{
    public BootstrapDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
                               ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<BootstrapDbContext>();
        DatabaseBootstrap.Configure(options, connectionString);
        return new BootstrapDbContext(options.Options);
    }
}
