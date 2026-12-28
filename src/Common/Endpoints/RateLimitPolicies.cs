namespace Common.Endpoints;

/// <summary>Names of the rate limit policies defined in Api. Modules only refer to them.</summary>
public static class RateLimitPolicies
{
    /// <summary>Per user.</summary>
    public const string SlotHolds = "slot-holds";

    /// <summary>Per user: file uploads.</summary>
    public const string Uploads = "uploads";

    /// <summary>Per user: friend requests.</summary>
    public const string FriendRequests = "friend-requests";

    /// <summary>Per user: creating teams, asking to join and inviting.</summary>
    public const string TeamRequests = "team-requests";

    /// <summary>Per user: creating and joining matches, inviting.</summary>
    public const string MatchRequests = "match-requests";

    /// <summary>Per user: topics, replies and complaints of the forum. The limits of a day live in Community.</summary>
    public const string ForumPosts = "forum-posts";

    /// <summary>Per user: scans and entries of a staff member.</summary>
    public const string Scans = "scans";

    /// <summary>Per IP: looking at an invitation without sign-in, so codes cannot be tried one by one.</summary>
    public const string InviteCodes = "invite-codes";

    /// <summary>Per IP: requests for an SMS code. Per-number limits live in Identity.</summary>
    public const string AuthCodes = "auth-codes";

    /// <summary>Per IP: code checks.</summary>
    public const string AuthVerify = "auth-verify";
}
