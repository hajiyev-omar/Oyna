namespace Companies.Domain;

internal enum ApplicationStatus
{
    Draft,
    Submitted,
    Approved,
    Rejected,
}

internal enum RejectReason
{
    Company,
    Documents,
    Domain,
    Contact,
    Other,
}

/// <summary>An HR's request to register one company. Changed only under its row lock (<c>ApplicationLock</c>).</summary>
internal sealed class CompanyApplication
{
    private CompanyApplication()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Shown to people as <c>C-{Number}</c>, assigned by the database.</summary>
    public long Number { get; private set; }

    /// <summary>One application per user.</summary>
    public Guid ApplicantId { get; private set; }

    public ApplicationStatus Status { get; private set; }

    public CompanyForm Form { get; private set; } = null!;

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>The last decision stays while a rejected application is corrected and reviewed again.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public RejectReason? RejectReason { get; private set; }

    public string? RejectMessage { get; private set; }

    public Guid? CompanyId { get; private set; }

    public bool IsEditable => Status is ApplicationStatus.Draft or ApplicationStatus.Rejected;

    public static CompanyApplication Start(Guid id, Guid applicantId, CompanyForm form, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicantId = applicantId,
        Status = ApplicationStatus.Draft,
        Form = form,
        Version = 1,
        CreatedAt = now,
        SavedAt = now,
    };

    public void Save(CompanyForm form, DateTimeOffset now)
    {
        Form = form;
        Touch(now);
    }

    /// <summary>The form or the document changed.</summary>
    public void Touch(DateTimeOffset now)
    {
        SavedAt = now;
        Version++;
    }

    public void Submit(DateTimeOffset now)
    {
        Status = ApplicationStatus.Submitted;
        SubmittedAt = now;
        Version++;
    }

    public void Approve(Guid adminId, Guid companyId, DateTimeOffset now)
    {
        Decide(ApplicationStatus.Approved, adminId, now);
        RejectReason = null;
        RejectMessage = null;
        CompanyId = companyId;
    }

    public void Reject(Guid adminId, RejectReason reason, string message, DateTimeOffset now)
    {
        Decide(ApplicationStatus.Rejected, adminId, now);
        RejectReason = reason;
        RejectMessage = message;
    }

    private void Decide(ApplicationStatus status, Guid adminId, DateTimeOffset now)
    {
        Status = status;
        DecidedBy = adminId;
        DecidedAt = now;
        Version++;
    }
}

internal enum FileKind
{
    Registration,
}

/// <summary>A document in the storage. <see cref="StorageKey"/> never leaves the server.</summary>
internal sealed class ApplicationFile
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const string Pdf = "application/pdf";

    public Guid Id { get; init; }

    public Guid ApplicationId { get; init; }

    public FileKind Kind { get; init; }

    public string Name { get; init; } = null!;

    public string ContentType { get; init; } = null!;

    public int SizeBytes { get; init; }

    public string StorageKey { get; init; } = null!;

    public DateTimeOffset UploadedAt { get; init; }

    public static string KeyOf(Guid applicationId, Guid fileId) => $"company-applications/{applicationId}/{fileId}";

    /// <summary>By the first bytes: the name and the header sent by the client prove nothing.</summary>
    public static bool IsPdf(ReadOnlySpan<byte> content) => content.StartsWith("%PDF-"u8);
}
