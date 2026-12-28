namespace Companies.Contracts;

/// <summary>Read-only facade of Companies for other modules.</summary>
public interface ICompaniesQueries
{
    /// <summary>Applications that were sent and not decided.</summary>
    Task<int> CountWaitingApplicationsAsync(CancellationToken cancellationToken);
}
