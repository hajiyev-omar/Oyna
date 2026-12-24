using Common.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Contracts;
using Players.Data;
using Players.Domain;

namespace Players.Facade;

internal sealed class PlayersQueries(PlayersDbContext db, IOptions<PlayersOptions> options) : IPlayersQueries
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
}
