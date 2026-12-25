using Bookings;
using Matches.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Bookings.</summary>
public static class MatchCreatedHandler
{
    public static Task Handle(MatchCreatedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleMatchCreatedAsync(scopes, message, cancellationToken);
}
