namespace Teams.Contracts;

/// <summary>Read-only facade of Teams for other modules.</summary>
public interface ITeamsQueries
{
    /// <summary>Null when there is no such team.</summary>
    Task<TeamRoster?> GetRosterAsync(Guid teamId, CancellationToken cancellationToken);
}

/// <param name="Managers">The captain and the deputies, also among <paramref name="Players"/>.</param>
public sealed record TeamRoster(IReadOnlyList<Guid> Players, IReadOnlyList<Guid> Managers);
