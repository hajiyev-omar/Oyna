using Common.Files;
using Common.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Contracts;
using Players.Data;
using Players.Domain;
using Players.Features;

namespace Players.Facade;

internal sealed class PlayersQueries(PlayersDbContext db, IFileStorage storage, IOptions<PlayersOptions> options) : IPlayersQueries
{
    public async Task<IReadOnlyDictionary<Guid, PlayerSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, PlayerSummary>();
        }

        var newMatches = options.Value.NewMatches;
        return await db.Players.AsNoTracking()
            .Where(p => userIds.Contains(p.Id))
            .ToDictionaryAsync(
                p => p.Id,
                p => new PlayerSummary(
                    p.Name, p.Position.ToString(), p.District, p.VisibleRating(newMatches), p.IsNew(newMatches), p.PhotoKey is not null),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> FindIdsByNameAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var folded = NameText.Fold(text);
        return await db.Players.AsNoTracking()
            .Where(p => p.NameSearch.Contains(folded))
            .Select(p => p.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> FindFriendsAsync(
        Guid userId, IReadOnlyCollection<Guid> among, CancellationToken cancellationToken) =>
        await db.Friendships.FriendIdsOf(userId).Where(id => among.Contains(id)).ToHashSetAsync(cancellationToken);

    public async Task<PlayerPhoto?> OpenPhotoAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var photo = await db.Players.AsNoTracking()
            .Where(p => p.Id == playerId)
            .Select(p => new { p.PhotoKey, p.PhotoType })
            .SingleOrDefaultAsync(cancellationToken);
        return photo?.PhotoKey is not null && await storage.OpenAsync(photo.PhotoKey, cancellationToken) is { } content
            ? new PlayerPhoto(content, photo.PhotoType!)
            : null;
    }

    public async Task<IReadOnlyDictionary<Guid, MatchRatingChange>> GetRatingChangesAsync(
        Guid playerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken) =>
        matchIds.Count == 0
            ? new Dictionary<Guid, MatchRatingChange>()
            : await db.RatingChanges.AsNoTracking()
                .Where(c => c.PlayerId == playerId && c.MatchId != null && matchIds.Contains(c.MatchId.Value))
                .ToDictionaryAsync(
                    c => c.MatchId!.Value,
                    c => c.WasNew
                        ? new MatchRatingChange(c.Kind.ToString(), null, null, null, IsNew: true)
                        : new MatchRatingChange(c.Kind.ToString(), c.Delta, c.RatingAfter - c.Delta, c.RatingAfter, IsNew: false),
                    cancellationToken);
}
