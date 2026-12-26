using System.Linq.Expressions;

namespace Identity.Domain;

internal enum UserStatus
{
    Active,
    Blocked,
}

internal sealed class User
{
    private User()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Short id for people ("ID 104882" in the admin panel), assigned by the database.</summary>
    public long Number { get; private set; }

    public string Phone { get; private set; } = null!;

    /// <summary>The stored status. A timed block ends by its date and stays <c>Blocked</c> here: ask <see cref="IsBlockedAt"/>.</summary>
    public UserStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? BlockedAt { get; private set; }

    /// <summary>Null while blocked: permanent.</summary>
    public DateTimeOffset? BlockedUntil { get; private set; }

    public string? BlockReason { get; private set; }

    /// <summary>Not null: the platform blocked the user for this many no-shows in 30 days.</summary>
    public int? BlockNoShows { get; private set; }

    public DateTimeOffset? WarnedAt { get; private set; }

    public string? WarningReason { get; private set; }

    /// <summary>Codes sent before this moment no longer count towards the hourly limits (an admin cleared the lock).</summary>
    public DateTimeOffset? LoginUnlockedAt { get; private set; }

    /// <summary>Claim <c>ver</c> of the access token. Raising it ends every access token issued before.</summary>
    public int SessionVersion { get; private set; }

    public static User Register(Guid id, string phone, DateTimeOffset now) =>
        new() { Id = id, Phone = phone, Status = UserStatus.Active, CreatedAt = now, SessionVersion = 1 };

    public static Expression<Func<User, bool>> BlockedAtTime(DateTimeOffset now) =>
        u => u.Status == UserStatus.Blocked && (u.BlockedUntil == null || u.BlockedUntil > now);

    public static Expression<Func<User, bool>> NotBlockedAt(DateTimeOffset now) =>
        u => u.Status != UserStatus.Blocked || u.BlockedUntil <= now;

    public bool IsBlockedAt(DateTimeOffset now) =>
        Status == UserStatus.Blocked && (BlockedUntil is null || BlockedUntil > now);

    public void Block(string reason, DateTimeOffset? until, DateTimeOffset now, int? noShows = null)
    {
        Status = UserStatus.Blocked;
        BlockedAt = now;
        BlockedUntil = until;
        BlockReason = reason;
        BlockNoShows = noShows;
        EndAccessTokens();
    }

    public void Unblock()
    {
        Status = UserStatus.Active;
        BlockedAt = null;
        BlockedUntil = null;
        BlockReason = null;
        BlockNoShows = null;
    }

    public void Warn(string reason, DateTimeOffset now)
    {
        WarnedAt = now;
        WarningReason = reason;
    }

    public void ClearWarning()
    {
        WarnedAt = null;
        WarningReason = null;
    }

    public void ChangePhone(string phone)
    {
        Phone = phone;
        EndAccessTokens();
    }

    public void ClearLoginLock(DateTimeOffset now) => LoginUnlockedAt = now;

    public void EndAccessTokens() => SessionVersion++;
}

/// <summary>Seeded reference table: the five role names of <see cref="Common.Identity.Roles"/>.</summary>
internal sealed class Role
{
    public string Name { get; init; } = null!;
}

internal sealed class UserRole
{
    public Guid UserId { get; init; }

    public string Role { get; init; } = null!;
}
