using Bookings;
using Championships.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Bookings.</summary>
public static class GameSlotReleasedHandler
{
    public static Task Handle(GameSlotReleasedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleGameSlotReleasedAsync(scopes, message, cancellationToken);
}
