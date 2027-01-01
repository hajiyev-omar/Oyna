using Access;
using Api.Database;
using Api.Docs;
using Api.Messaging;
using Api.Security;
using Bookings;
using Championships;
using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Community;
using Companies;
using Fields;
using Identity;
using Matches;
using Players;
using Settings;
using Teams;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddApiSecurity(builder.Configuration);
builder.Services.AddUserContext();
builder.Services.AddDatabaseBootstrap(builder.Configuration);
builder.Services.AddIdentity(builder.Configuration);
builder.Services.AddFileStorage(builder.Configuration);
builder.Services.AddFields(builder.Configuration);
builder.Services.AddCompanies(builder.Configuration);
builder.Services.AddPlayers(builder.Configuration);
builder.Services.AddTeams(builder.Configuration);
builder.Services.AddSettings(builder.Configuration);
builder.Services.AddBookings(builder.Configuration);
builder.Services.AddMatches(builder.Configuration);
builder.Services.AddAccess(builder.Configuration);
builder.Services.AddChampionships(builder.Configuration);
builder.Services.AddCommunity(builder.Configuration);
builder.Services.AddModuleHandlers(typeof(Program).Assembly);   // the dashboard, which belongs to no module
builder.Services.AddHandlerDecorators();   // once, after every module: see HandlerRegistration
builder.Host.UseOynaMessaging(builder.Configuration);
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddApiDocs();   // OpenAPI document and Swagger UI: Development only
}

var app = builder.Build();

// Separate deployment step: `dotnet run --project src/Api -- --migrate`. Never on application start.
if (args.Contains("--migrate"))
{
    await app.Services.MigrateAllAsync(CancellationToken.None);
    return;
}

// Test data for local work, on request: `dotnet run --project src/Api -- --seed`. Adds only what is missing.
if (args.Contains("--seed"))
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("--seed works only in Development.");
    }

    // Wolverine stores the timers of the seeded matches only while it runs. Any free port: the Api may be running too.
    app.Urls.Clear();
    app.Urls.Add("http://127.0.0.1:0");
    await app.Services.SettleSeededMatchesAsync(CancellationToken.None);
    await app.StartAsync();
    await app.Services.SeedAllAsync(CancellationToken.None);
    await app.StopAsync();
    return;
}

// Unexpected failures: 500 with a ProblemDetails body and no exception text (Failure -> 500, CLAUDE.md).
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseApiDocs();
}

app.UseCors(ApiSecurity.WebCorsPolicy);   // before authentication: preflights carry no token
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();   // after authentication: the limit is per user

app.MapGet("/health/live", () => Results.Ok());

var api = app.MapGroup("/api/v1");
api.MapIdentity();
api.MapFields();
api.MapCompanies();
api.MapPlayers();
api.MapTeams();
api.MapSettings();
api.MapBookings();
api.MapMatches();
api.MapAccess();
api.MapChampionships();
api.MapCommunity();
api.MapModuleEndpoints(typeof(Program).Assembly);   // the dashboard

app.Run();

// Needed by WebApplicationFactory in IntegrationTests.
public partial class Program;
