using Api.Database;
using Api.Docs;
using Api.Messaging;
using Api.Placeholders;
using Api.Security;
using Bookings;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddApiSecurity(builder.Configuration);
builder.Services.AddUserContext();
builder.Services.AddDatabaseBootstrap(builder.Configuration);
builder.Services.AddIdentity(builder.Configuration);
builder.Services.AddBookings(builder.Configuration);
builder.Services.TryAddSingleton<IFieldsQueries, FieldsQueriesPlaceholder>();   // until the Fields module exists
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
api.MapBookings();

app.Run();

// Needed by WebApplicationFactory in IntegrationTests.
public partial class Program;
