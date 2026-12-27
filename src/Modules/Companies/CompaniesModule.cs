using Common.Endpoints;
using Common.Files;
using Common.Messaging;
using Companies.Contracts;
using Companies.Data;
using Companies.Facade;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Companies;

/// <summary>Companies, their HR users and the applications they come from. Needs <c>AddFileStorage</c>.</summary>
public static class CompaniesModule
{
    internal const string Schema = "companies";

    public static IServiceCollection AddCompanies(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<CompaniesDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICompaniesQueries, CompaniesQueries>();

        services.AddModuleHandlers(typeof(CompaniesModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(CompaniesModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapCompanies(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(CompaniesModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateCompaniesAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompaniesDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    public static async Task SeedCompaniesAsync(
        this IServiceProvider services, Guid applicantId, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<CompaniesDbContext>(),
            scope.ServiceProvider.GetRequiredService<IFileStorage>(),
            applicantId,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
