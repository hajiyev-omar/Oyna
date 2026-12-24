namespace Companies.Domain;

/// <summary>A legal entity. No money, no limits: only who it is and which email domain is its own.</summary>
internal sealed class Company
{
    private Company()
    {
    }

    public Guid Id { get; private set; }

    public Guid ApplicationId { get; private set; }

    public string Name { get; private set; } = null!;

    public string Voen { get; private set; } = null!;

    public string EmailDomain { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The form of a submitted application is complete.</summary>
    public static Company Create(Guid id, CompanyApplication application, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = application.Id,
        Name = application.Form.CompanyName!,
        Voen = application.Form.Voen!,
        EmailDomain = application.Form.EmailDomain!,
        CreatedAt = now,
    };
}

/// <summary>A user who manages a company. A user has at most one.</summary>
internal sealed class CompanyHr
{
    public Guid UserId { get; init; }

    public Guid CompanyId { get; init; }

    public DateTimeOffset AddedAt { get; init; }
}
