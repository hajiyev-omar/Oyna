using System.ComponentModel;
using Access.Contracts;
using Matches.Contracts;
using Players.Contracts;

namespace Identity.Features.Admin;

/// <summary>The numbers and the table of A-08, put together from what the other modules know.</summary>
/// <param name="Matches">Finished matches with a place of the user, no-shows included.</param>
/// <param name="Complaints">"Bu o deyildi" about the user.</param>
/// <param name="Events">The last 30 days, newest first.</param>
internal sealed record UserHistory(int Matches, int NoShows, int Complaints, IReadOnlyList<UserHistory.Event> Events)
{
    private const int Days = 30;

    /// <param name="RatingChange">Null when not written yet, not changed, or hidden: the player was new.</param>
    internal sealed record Event(
        [property: Description("Played, NoShow, LateLeave or Complaint")] string Kind,
        DateTimeOffset At,
        Guid MatchId,
        DateTimeOffset StartsAt,
        string ComplexName,
        int? RatingChange,
        Guid? DisputeId,
        [property: Description("Rejected or NoResult")] string? Decision);

    public static async Task<UserHistory> LoadAsync(
        Guid userId,
        DateTimeOffset now,
        IMatchesQueries matches,
        IAccessQueries access,
        IPlayersQueries players,
        CancellationToken cancellationToken)
    {
        var history = await matches.GetHistoryAsync(userId, now.AddDays(-Days), cancellationToken);
        var missed = (await access.GetNoShowsOfAsync(userId, cancellationToken)).Select(n => n.MatchId).ToHashSet();
        var changes = await players.GetRatingChangesAsync(userId, [.. history.Matches.Select(m => m.MatchId)], cancellationToken);

        IEnumerable<Event> events =
        [
            .. history.Matches.Select(m => new Event(
                m.LeftLate ? "LateLeave" : missed.Contains(m.MatchId) ? "NoShow" : "Played",
                m.StartsAt, m.MatchId, m.StartsAt, m.ComplexName, changes.GetValueOrDefault(m.MatchId)?.Delta,
                DisputeId: null, Decision: null)),
            .. history.RecentComplaints.Select(c => new Event(
                "Complaint", c.OpenedAt, c.MatchId, c.StartsAt, c.ComplexName, RatingChange: null, c.DisputeId, c.Decision)),
        ];
        return new UserHistory(
            history.FinishedMatches, missed.Count, history.Complaints, [.. events.OrderByDescending(e => e.At).ThenBy(e => e.MatchId)]);
    }
}
