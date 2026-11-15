using Api.Database;
using Bookings;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDatabaseBootstrap(builder.Configuration);
builder.Services.AddBookings(builder.Configuration);

var app = builder.Build();

// Separate deployment step: `dotnet run --project src/Api -- --migrate`. Never on application start.
if (args.Contains("--migrate"))
{
    await app.Services.MigrateAllAsync(CancellationToken.None);
    return;
}

app.MapGet("/health/live", () => Results.Ok());

app.Run();

// Needed by WebApplicationFactory in IntegrationTests.
public partial class Program;
