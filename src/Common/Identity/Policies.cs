namespace Common.Identity;

/// <summary>Role names as they appear in the <c>role</c> claim of our JWT. Seeded by the Identity module.</summary>
public static class Roles
{
    public const string Player = "Player";
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string CompanyHr = "CompanyHr";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Player, Owner, Staff, CompanyHr, Admin];
}

/// <summary>Authorization policy names, one per role and one for the owner panel. Defined in Api.</summary>
public static class Policies
{
    public const string Player = "player";
    public const string Owner = "owner";
    public const string Staff = "staff";
    public const string CompanyHr = "company-hr";
    public const string Admin = "admin";

    /// <summary>The owner of a complex or its staff. What they may do there is decided by the module.</summary>
    public const string OwnerSide = "owner-side";
}
