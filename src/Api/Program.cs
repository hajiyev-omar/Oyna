using Api.Database;
using Api.Security;
using Bookings;
using Common.Identity;
using Common.Messaging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiSecurity(builder.Configuration);
builder.Services.AddUserContext();
builder.Services.AddDatabaseBootstrap(builder.Configuration);
builder.Services.AddBookings(builder.Configuration);
builder.Services.AddHandlerDecorators();   // once, after every module: see HandlerRegistration

var app = builder.Build();

// Separate deployment step: `dotnet run --project src/Api -- --migrate`. Never on application start.
if (args.Contains("--migrate"))
{
    await app.Services.MigrateAllAsync(CancellationToken.None);
    return;
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();   // after authentication: the limit is per user

app.MapGet("/health/live", () => Results.Ok());

var api = app.MapGroup("/api/v1");
api.MapBookings();

app.Run();

// Needed by WebApplicationFactory in IntegrationTests.
public partial class Program;
