using Access;
using Bookings.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches and Access; a retry repeats both.</summary>
public static class BookingCompletedHandler
{
    public static async Task Handle(BookingCompletedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken)
    {
        await MatchesModule.HandleBookingCompletedAsync(scopes, message, cancellationToken);
        await AccessModule.HandleBookingCompletedAsync(scopes, message, cancellationToken);
    }
}
