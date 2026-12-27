using Access.Contracts;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Companies.Contracts;
using Fields.Contracts;
using FluentValidation;
using Identity.Consumers;
using Identity.Contracts;
using Identity.Data;
using Identity.Domain;
using Identity.Facade;
using Identity.Features;
using Identity.Features.Admin;
using Identity.Security;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Identity;

/// <summary>Sign-in by phone and SMS code, roles, refresh tokens. Issues the JWTs that Api validates.</summary>
public static class IdentityModule
{
    internal const string Schema = "identity";

    public static IServiceCollection AddIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<IdentityDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<IdentityOptions>()
            .Bind(configuration.GetSection(IdentityOptions.SectionName))
            // The SMS sender is a stub that logs codes: refuse to start anywhere it could reach real users.
            .Validate<IHostEnvironment>(
                (_, environment) => environment.IsDevelopment() || environment.IsEnvironment("Testing"),
                "The SMS sender is a logging stub, allowed only in Development and Testing. Add a real provider first.")
            .Validate<IHostEnvironment>(
                (options, environment) => options.TestCode is null || environment.IsDevelopment(),
                "Identity:TestCode is a fixed sign-in code, allowed only in Development. Remove it from the configuration.")
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<IdentityOptions>, IdentityOptionsValidator>());
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<Secrets>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<AdminActions>();
        services.AddScoped<RoleGrant>();
        services.AddScoped<StaffRole>();
        services.AddScoped<UserBlocks>();
        services.AddScoped<NoShowBlock>();
        services.AddScoped<IIdentityQueries, IdentityQueries>();
        services.TryAddSingleton<ISmsSender, LoggingSmsSender>();

        services.AddModuleHandlers(typeof(IdentityModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(IdentityModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapIdentity(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(IdentityModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleFieldApplicationApprovedAsync(
        IServiceScopeFactory scopes, FieldApplicationApprovedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RoleGrant>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleCompanyApplicationApprovedAsync(
        IServiceScopeFactory scopes, CompanyApplicationApprovedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RoleGrant>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleStaffChangedAsync(
        IServiceScopeFactory scopes, StaffChangedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StaffRole>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleNoShowLimitReachedAsync(
        IServiceScopeFactory scopes, NoShowLimitReachedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NoShowBlock>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api). Returns the ids of the test users.</summary>
    public static async Task<(Guid OwnerId, Guid CompanyApplicantId, IReadOnlyList<Guid> FieldApplicantIds,
        IReadOnlyList<Guid> PlayerIds, IReadOnlyList<Guid> SquadPlayerIds)> SeedIdentityAsync(
        this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
