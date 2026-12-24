using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fields.Data;

/// <summary>Design-time only (dotnet ef). Reads ConnectionStrings__Database; no credentials are embedded.</summary>
internal sealed class FieldsDbContextFactory : IDesignTimeDbContextFactory<FieldsDbContext>
{
    public FieldsDbContext CreateDbContext(string[] args)
    {
        // `migrations add` does not connect, so a credential-less placeholder is enough when the variable is absent.
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
                               ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<FieldsDbContext>();
        FieldsModule.ConfigureDbContext(options, connectionString);
        return new FieldsDbContext(options.Options);
    }
}
