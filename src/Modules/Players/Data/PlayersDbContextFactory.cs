using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Players.Data;

/// <summary>Design-time only (dotnet ef). Reads ConnectionStrings__Database; no credentials are embedded.</summary>
internal sealed class PlayersDbContextFactory : IDesignTimeDbContextFactory<PlayersDbContext>
{
    public PlayersDbContext CreateDbContext(string[] args)
    {
        // `migrations add` does not connect, so a credential-less placeholder is enough when the variable is absent.
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
                               ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<PlayersDbContext>();
        PlayersModule.ConfigureDbContext(options, connectionString);
        return new PlayersDbContext(options.Options);
    }
}
