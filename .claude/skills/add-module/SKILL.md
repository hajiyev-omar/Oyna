---
name: add-module
description: Add a new business module to the Oyna modular monolith — module assembly, Contracts assembly, own DbContext and schema, registration in the API, and boundary tests. Use when the user asks to add a module, a new business area, or a bounded context.
argument-hint: <ModuleName and what it owns, e.g. "Championships — championships, applications, brackets">
---

# Add a Module

A module is a business area (Bookings, Matches), not a table. Before creating one, check the module table
in `CLAUDE.md`: if the data clearly belongs to an existing module, add a feature there instead and say so.

## Workflow

1. **Name it.** PascalCase plural noun: `Championships`. Schema: lowercase, same word: `championships`.

2. **Create two projects.**
   - `src/Modules/{Module}/{Module}.csproj` — references `SharedKernel`, `Common`, and only the `*.Contracts`
     projects whose events it consumes. Never another module's implementation project.
   - `src/Modules/{Module}.Contracts/{Module}.Contracts.csproj` — no project or package references.
   Add both to `Oyna.slnx`.

3. **Module entry point** — the only public type:

```csharp
namespace Championships;

public static class ChampionshipsModule
{
    public static IServiceCollection AddChampionships(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");
        services.AddDbContext<ChampionshipsDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);

        services.AddModuleHandlers(typeof(ChampionshipsModule).Assembly);   // Scrutor scan, publicOnly: false
        services.AddValidatorsFromAssembly(typeof(ChampionshipsModule).Assembly, includeInternalTypes: true);
        return services;
    }

    public static IEndpointRouteBuilder MapChampionships(this IEndpointRouteBuilder app)
    {
        app.MapModuleEndpoints(typeof(ChampionshipsModule).Assembly);       // discovers internal IEndpoint types
        return app;
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateChampionshipsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChampionshipsDbContext>().Database.MigrateAsync(cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();

    internal const string Schema = "championships";
}
```

   Validation and logging are not added here: Api calls `AddHandlerDecorators()` once, after every module.
   A module per call would wrap the handlers of earlier modules twice.

4. **DbContext** in `Data/`, `internal sealed`:
   - `modelBuilder.HasDefaultSchema(ChampionshipsModule.Schema);`
   - `modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChampionshipsDbContext).Assembly);`
   - Configurations in `Data/Configurations/`. No FK or navigation to entities of other modules — store the Id.
   - Add a design-time factory reading `ConnectionStrings__Database` from the environment (no embedded credentials).

5. **Folders:** `Domain/`, `Features/`, `Data/`; `Consumers/`, `Timers/` and `Facade/` when needed.

6. **Register in `src/Api/Program.cs`:** `builder.Services.AddChampionships(builder.Configuration);`,
   (before `AddHandlerDecorators()`), `api.MapChampionships();`, and add `MigrateChampionshipsAsync` to `MigrateAllAsync` in
   `src/Api/Database/DatabaseBootstrap.cs`. Test data goes to `SeedAllAsync` there.

7. **Wolverine:** if the module consumes events or has timers, add a `public static` handler per message to `src/Api/Messaging`
   that calls `Handle{Message}Async` of `{Module}Module`. Wolverine needs public types, a module has only one. Local queues are durable
   already. Publishing goes through `IDbContextOutbox<{Module}DbContext>` (package `WolverineFx.EntityFrameworkCore`).

8. **Boundary tests:** reference both projects in `tests/ArchitectureTests/ArchitectureTests.csproj`; the modules are found by
   their assemblies. Run them and accept the new contract snapshot.

9. **Initial migration:**
   `dotnet ef migrations add Initial{Module} --project src/Modules/{Module} --startup-project src/Api --context {Module}DbContext --output-dir Data/Migrations`

10. **Update `CLAUDE.md`:** the module table and, for a new file in `docs/api`, the lists of contracts.

11. **Verify:** `dotnet build Oyna.slnx` and `dotnet test --filter "FullyQualifiedName~ArchitectureTests"`.

## Do not

- Do not create a `Shared` or `Common` module for business data. Shared business data means a boundary is wrong.
- Do not reference another module's internals to "just read one field". Use its read-only facade from `*.Contracts`; keep a local read model only for hot paths that filter or join.
- Do not put entities, DbContexts or handlers in `*.Contracts`.
