using Access;
using Matches.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Access.</summary>
public static class SeatReleasedHandler
{
    public static Task Handle(SeatReleasedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        AccessModule.HandleSeatReleasedAsync(scopes, message, cancellationToken);
}
