namespace Community.Contracts;

/// <summary>Read-only facade of Community for other modules.</summary>
public interface ICommunityQueries
{
    /// <summary>Complaints about messages of the forum without a decision. One message can have several.</summary>
    Task<int> CountOpenComplaintsAsync(CancellationToken cancellationToken);
}
