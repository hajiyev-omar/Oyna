---
name: add-module
description: Add a new business module to the Oyna modular monolith — module assembly, Contracts assembly, own DbContext and schema, registration in the API, and boundary tests. Use when the user asks to add a module, a new business area, or a bounded context.
argument-hint: <ModuleName and what it owns, e.g. "Championships — championships, applications, brackets">
---

# Add a Module

A module is a business area (Bookings, Payments), not a table. Before creating one, check the module table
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
        services.AddDbContextWithWolverineIntegration<ChampionshipsDbContext>(options => options
            .UseNpgsql(configuration.GetConnectionString("Database"),
                pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention());

        services.AddModuleHandlers(typeof(ChampionshipsModule).Assembly);   // Scrutor scan, publicOnly: false, decorators
        services.AddValidatorsFromAssembly(typeof(ChampionshipsModule).Assembly, includeInternalTypes: true);
        return services;
    }

    public static IEndpointRouteBuilder MapChampionships(this IEndpointRouteBuilder app)
    {
        app.MapModuleEndpoints(typeof(ChampionshipsModule).Assembly);       // discovers internal IEndpoint types
        return app;
    }

    internal const string Schema = "championships";
}
```

4. **DbContext** in `Data/`, `internal sealed`:
   - `modelBuilder.HasDefaultSchema(ChampionshipsModule.Schema);`
   - `modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChampionshipsDbContext).Assembly);`
   - Configurations in `Data/Configurations/`. No FK or navigation to entities of other modules — store the Id.
   - Add a design-time factory reading `ConnectionStrings__Database` from the environment (no embedded credentials).

5. **Folders:** `Domain/`, `Features/`, `Data/`, `Consumers/` (only if it consumes integration events).

6. **Register in `src/Api/Program.cs`:** `builder.Services.AddChampionships(builder.Configuration);`,
   `app.MapChampionships();`, and add the module's `MigrateAsync` call to the `--migrate` path.
   Add a readiness check for the new DbContext.

7. **Wolverine:** if the module consumes events, make sure its assembly is included in Wolverine's handler
   discovery (`opts.Discovery.IncludeAssembly(...)`) and the queue is durable.

8. **Boundary tests:** add the module to the module lists in `tests/ArchitectureTests`
   (project references, exported types, contracts dependencies, schema ownership). Run them.

9. **Initial migration:**
   `dotnet ef migrations add Initial{Module} --project src/Modules/{Module} --startup-project src/Api --context {Module}DbContext --output-dir Data/Migrations`

10. **Update `CLAUDE.md`:** add a row to the module table.

11. **Verify:** `dotnet build Oyna.slnx` and `dotnet test --filter "FullyQualifiedName~ArchitectureTests"`.

## Do not

- Do not create a `Shared` or `Common` module for business data. Shared business data means a boundary is wrong.
- Do not reference another module's internals to "just read one field". Use its read-only facade from `*.Contracts`; keep a local read model only for hot paths that filter or join.
- Do not put entities, DbContexts or handlers in `*.Contracts`.
