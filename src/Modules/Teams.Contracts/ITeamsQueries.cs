namespace Teams.Contracts;

/// <summary>Read-only facade of Teams for other modules.</summary>
public interface ITeamsQueries
{
    /// <summary>Null when there is no such team.</summary>
    Task<TeamRoster?> GetRosterAsync(Guid teamId, CancellationToken cancellationToken);

    /// <summary>By team id. Teams that do not exist are absent.</summary>
    Task<IReadOnlyDictionary<Guid, TeamCard>> GetCardsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken);

    /// <summary>The teams this user is the captain of, by name. Deputies are not captains.</summary>
    Task<IReadOnlyList<TeamCard>> GetTeamsOfCaptainAsync(Guid userId, CancellationToken cancellationToken);
}

/// <param name="Managers">The captain and the deputies, also among <paramref name="Players"/>.</param>
public sealed record TeamRoster(IReadOnlyList<Guid> Players, IReadOnlyList<Guid> Managers);

/// <param name="Rating">Null while <paramref name="IsNew"/>.</param>
/// <param name="RatingForOrder">For sorting teams: the rating, or the one every team starts with while <paramref name="IsNew"/>.</param>
/// <param name="Players">The captain first, then by the time of joining.</param>
public sealed record TeamCard(
    Guid Id, string Name, Guid CaptainId, int? Rating, bool IsNew, int RatingForOrder, IReadOnlyList<Guid> Players);
