namespace Bookings.Domain;

/// <summary>The last request of a game for an hour. A message with the same or a lower number was done already or came too late.</summary>
internal sealed class GameSlot
{
    private GameSlot()
    {
    }

    public GameSlot(Guid gameId) => GameId = gameId;

    public Guid GameId { get; private set; }

    public long RequestNo { get; private set; }

    /// <summary>The hour the game has now.</summary>
    public Guid? BookingId { get; private set; }

    public void Answer(long requestNo, Guid? bookingId) => (RequestNo, BookingId) = (requestNo, bookingId);
}
