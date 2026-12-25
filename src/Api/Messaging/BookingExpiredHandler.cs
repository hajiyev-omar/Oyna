using Bookings.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class BookingExpiredHandler
{
    public static Task Handle(BookingExpiredV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleBookingExpiredAsync(scopes, message, cancellationToken);
}
