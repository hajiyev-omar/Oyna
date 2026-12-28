using Bookings.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class BookingCancelledHandler
{
    public static Task Handle(BookingCancelledV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleBookingCancelledAsync(scopes, message, cancellationToken);
}
