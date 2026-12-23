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

    public string Phone { get; private set; } = null!;

    public UserStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static User Register(Guid id, string phone, DateTimeOffset now) =>
        new() { Id = id, Phone = phone, Status = UserStatus.Active, CreatedAt = now };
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
