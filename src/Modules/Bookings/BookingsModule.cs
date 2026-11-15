using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookings;

public static class BookingsModule
{
    internal const string Schema = "bookings";

    public static IServiceCollection AddBookings(this IServiceCollection services, IConfiguration configuration)
    {
        // Slice 1: DbContext, handlers and validators are registered here once HoldSlot is approved.
        return services;
    }
}
