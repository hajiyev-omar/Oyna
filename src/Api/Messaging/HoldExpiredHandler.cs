using Bookings;

namespace Api.Messaging;

/// <summary>
/// Wolverine requires public handler types, and a module exposes only its <c>{Module}Module</c> class (rule 1).
/// So the handler sits here and hands the message to Bookings, which owns the logic.
/// </summary>
public static class HoldExpiredHandler
{
    public static Task Handle(BookingsModule.HoldExpired message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleHoldExpiredAsync(scopes, message, cancellationToken);
}
