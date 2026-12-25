using Bookings;
using Matches.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Bookings.</summary>
public static class MatchCancelledHandler
{
    public static Task Handle(MatchCancelledV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleMatchCancelledAsync(scopes, message, cancellationToken);
}
