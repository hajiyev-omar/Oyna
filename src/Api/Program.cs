using Bookings;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddBookings(builder.Configuration);

var app = builder.Build();

app.MapGet("/health/live", () => Results.Ok());

app.Run();

// Needed by WebApplicationFactory in IntegrationTests.
public partial class Program;
