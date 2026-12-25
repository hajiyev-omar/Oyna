using Bookings;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Bookings.</summary>
public static class BookingEndedHandler
{
    public static Task Handle(BookingsModule.BookingEnded message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleBookingEndedAsync(scopes, message, cancellationToken);
}
