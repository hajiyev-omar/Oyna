using Matches.Contracts;
using SharedKernel;

namespace Bookings.Domain;

/// <summary>
/// T10. The row of the booking can be a moment behind: its match is cancelled, or it is being saved, or the hold has run out. People see and
/// decide by what is true already.
/// </summary>
internal static class CancellationRules
{
    public static BookingStatus StatusOf(Booking booking, BookedMatch? match, DateTimeOffset now) => booking.Status switch
    {
        BookingStatus.Held or BookingStatus.Confirmed when match is { CancelReason: not null } => BookingStatus.Cancelled,
        BookingStatus.Held when match is not null => BookingStatus.Confirmed,
        BookingStatus.Held when booking.HoldExpiresAt <= now => BookingStatus.Expired,
        _ => booking.Status,
    };

    /// <summary>Null when it can be cancelled now. Ask under the lock of the field before doing it.</summary>
    public static Error? Check(Booking booking, BookedMatch? match, DateTimeOffset now) =>
        booking.Kind == BookingKind.Championship ? BookingErrors.ChampionshipGame
        : StatusOf(booking, match, now) switch
        {
            BookingStatus.Cancelled => BookingErrors.AlreadyCancelled(booking.CancelReason?.ToString() ?? match!.CancelReason),
            BookingStatus.Expired => BookingErrors.AlreadyCancelled(by: null),
            BookingStatus.Completed => BookingErrors.AlreadyStarted,
            _ => booking.StartsAt <= now ? BookingErrors.AlreadyStarted : null,
        };
}
