using System.Collections.Concurrent;
using Matches.Contracts;

namespace IntegrationTests.Matches;

/// <summary>Test subscriber for the seat events, see <see cref="Bookings.BookingEventsHandler"/>.</summary>
public static class SeatEventsHandler
{
    private static readonly ConcurrentQueue<(Guid MatchId, Guid PlayerId, string What)> Received = new();

    public static void Handle(SeatTakenV1 message) => Received.Enqueue((message.MatchId, message.PlayerId, message.Source));

    public static void Handle(SeatReleasedV1 message) => Received.Enqueue((message.MatchId, message.PlayerId, message.Reason));

    /// <summary>Sources and reasons of one match, in no order: the two events travel in different queues.</summary>
    internal static async Task<IReadOnlyList<(Guid PlayerId, string What)>> WaitForAsync(Guid matchId, int count)
    {
        for (var i = 0; i < 400 && Received.Count(e => e.MatchId == matchId) < count; i++)
        {
            await Task.Delay(25);
        }

        return [.. Received.Where(e => e.MatchId == matchId).Select(e => (e.PlayerId, e.What))];
    }
}
