using Championships.Contracts;
using Championships.Data;
using Microsoft.EntityFrameworkCore;
using Teams.Contracts;

namespace Championships.Facade;

internal sealed class ChampionshipsQueries(ChampionshipsDbContext db, ITeamsQueries teams) : IChampionshipsQueries
{
    public async Task<IReadOnlyDictionary<Guid, GameCard>> GetGamesAsync(
        IReadOnlyCollection<Guid> gameIds, CancellationToken cancellationToken)
    {
        if (gameIds.Count == 0)
        {
            return new Dictionary<Guid, GameCard>();
        }

        var games = await (from game in db.Games.AsNoTracking()
                           join championship in db.Championships on game.ChampionshipId equals championship.Id
                           where gameIds.Contains(game.Id)
                           select new
                           {
                               game.Id,
                               Name = championship.NameAz!,   // there are games only after publishing
                               TeamA = db.Applications.Where(a => a.Id == game.ApplicationA).Select(a => (Guid?)a.TeamId).FirstOrDefault(),
                               TeamB = db.Applications.Where(a => a.Id == game.ApplicationB).Select(a => (Guid?)a.TeamId).FirstOrDefault(),
                           })
            .ToListAsync(cancellationToken);
        var cards = await teams.GetCardsAsync(
            [.. games.SelectMany(g => new[] { g.TeamA, g.TeamB }).OfType<Guid>().Distinct()], cancellationToken);
        return games.ToDictionary(g => g.Id, g => new GameCard(g.Name, NameOf(g.TeamA), NameOf(g.TeamB)));

        string? NameOf(Guid? teamId) => teamId is { } id ? cards.GetValueOrDefault(id)?.Name : null;
    }
}
