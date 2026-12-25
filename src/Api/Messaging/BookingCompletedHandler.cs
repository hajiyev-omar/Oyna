using Bookings.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class BookingCompletedHandler
{
    public static Task Handle(BookingCompletedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleBookingCompletedAsync(scopes, message, cancellationToken);
}
