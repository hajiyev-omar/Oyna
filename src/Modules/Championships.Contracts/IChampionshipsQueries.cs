namespace Championships.Contracts;

/// <summary>Read-only facade of Championships for other modules.</summary>
public interface IChampionshipsQueries
{
    /// <summary>By the id of the game. Games that do not exist are absent.</summary>
    Task<IReadOnlyDictionary<Guid, GameCard>> GetGamesAsync(IReadOnlyCollection<Guid> gameIds, CancellationToken cancellationToken);
}

/// <param name="ChampionshipName">In Azerbaijani.</param>
/// <param name="TeamA">Null, as <paramref name="TeamB"/>, while the team is not known.</param>
public sealed record GameCard(string ChampionshipName, string? TeamA, string? TeamB);
