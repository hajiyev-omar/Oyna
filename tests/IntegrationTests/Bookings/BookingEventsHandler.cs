using System.Collections.Concurrent;
using Bookings.Contracts;

namespace IntegrationTests.Bookings;

/// <summary>
/// Test subscriber for Bookings events, discovered by Wolverine in the harness host. Public because Wolverine accepts
/// only public handlers. Static, because a durable envelope may be recovered and handled by another test's host.
/// </summary>
public static class BookingEventsHandler
{
    private static readonly ConcurrentQueue<object> Received = new();

    public static void Handle(SlotHeldV1 message) => Received.Enqueue(message);

    public static void Handle(BookingExpiredV1 message) => Received.Enqueue(message);

    public static void Handle(BookingCancelledV1 message) => Received.Enqueue(message);

    /// <summary>Everything delivered so far for one booking.</summary>
    internal static IReadOnlyList<object> For(Guid bookingId) =>
        Received.Where(m => m switch
        {
            SlotHeldV1 e => e.BookingId == bookingId,
            BookingExpiredV1 e => e.BookingId == bookingId,
            BookingCancelledV1 e => e.BookingId == bookingId,
            _ => false,
        }).ToList();

    /// <summary>SlotHeldV1 for a field: the only way to find events of a booking whose id the test never learned.</summary>
    internal static IReadOnlyList<SlotHeldV1> ForField(Guid fieldId) =>
        Received.OfType<SlotHeldV1>().Where(e => e.FieldId == fieldId).ToList();

    /// <summary>Waits until <paramref name="count"/> events of type <typeparamref name="T"/> for the booking arrive.</summary>
    internal static async Task<IReadOnlyList<T>> WaitForAsync<T>(Guid bookingId, int count = 1, int seconds = 10)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            var found = For(bookingId).OfType<T>().ToList();
            if (found.Count >= count)
            {
                return found;
            }

            await Task.Delay(50);
        }

        return For(bookingId).OfType<T>().ToList();
    }
}
