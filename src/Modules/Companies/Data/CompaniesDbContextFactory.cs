using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Companies.Data;

/// <summary>Design-time only (dotnet ef). Reads ConnectionStrings__Database; no credentials are embedded.</summary>
internal sealed class CompaniesDbContextFactory : IDesignTimeDbContextFactory<CompaniesDbContext>
{
    public CompaniesDbContext CreateDbContext(string[] args)
    {
        // `migrations add` does not connect, so a credential-less placeholder is enough when the variable is absent.
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
                               ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<CompaniesDbContext>();
        CompaniesModule.ConfigureDbContext(options, connectionString);
        return new CompaniesDbContext(options.Options);
    }
}
