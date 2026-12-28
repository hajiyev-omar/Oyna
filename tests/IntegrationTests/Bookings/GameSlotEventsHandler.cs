using System.Collections.Concurrent;
using Bookings.Contracts;

namespace IntegrationTests.Bookings;

/// <summary>Test subscriber for the answers to games, see <see cref="BookingEventsHandler"/>.</summary>
public static class GameSlotEventsHandler
{
    private static readonly ConcurrentQueue<(Guid GameId, string What)> Received = new();

    public static void Handle(GameSlotTakenV1 message) => Received.Enqueue((message.GameId, $"{message.Version} Taken"));

    public static void Handle(GameSlotRefusedV1 message) => Received.Enqueue((message.GameId, $"{message.Version} {message.Reason}"));

    /// <summary>In no order: the two events travel in different queues.</summary>
    internal static async Task<IReadOnlyList<string>> WaitForAsync(Guid gameId, int count)
    {
        for (var i = 0; i < 400 && Received.Count(e => e.GameId == gameId) < count; i++)
        {
            await Task.Delay(25);
        }

        return [.. Received.Where(e => e.GameId == gameId).Select(e => e.What)];
    }
}
