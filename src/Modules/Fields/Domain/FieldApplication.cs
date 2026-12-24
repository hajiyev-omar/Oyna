namespace Fields.Domain;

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
    Address,
    Photos,
    Other,
}

/// <summary>An owner's request to join with one complex. Changed only under its row lock (<c>ApplicationLock</c>).</summary>
internal sealed class FieldApplication
{
    private FieldApplication()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Shown to people as <c>P-{Number}</c>, assigned by the database.</summary>
    public long Number { get; private set; }

    public Guid ApplicantId { get; private set; }

    public ApplicationStatus Status { get; private set; }

    public ApplicationForm Form { get; private set; } = null!;

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public DateTimeOffset? ContractAcceptedAt { get; private set; }

    /// <summary>The last decision stays while a rejected application is corrected and reviewed again.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public RejectReason? RejectReason { get; private set; }

    public string? RejectMessage { get; private set; }

    public Guid? ComplexId { get; private set; }

    public bool IsEditable => Status is ApplicationStatus.Draft or ApplicationStatus.Rejected;

    public static FieldApplication Start(Guid id, Guid applicantId, ApplicationForm form, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicantId = applicantId,
        Status = ApplicationStatus.Draft,
        Form = form,
        Version = 1,
        CreatedAt = now,
        SavedAt = now,
    };

    public void Save(ApplicationForm form, DateTimeOffset now)
    {
        Form = form;
        Touch(now);
    }

    /// <summary>The form or a file changed.</summary>
    public void Touch(DateTimeOffset now)
    {
        SavedAt = now;
        Version++;
    }

    public void Submit(DateTimeOffset now)
    {
        Status = ApplicationStatus.Submitted;
        SubmittedAt = now;
        ContractAcceptedAt = now;
        Version++;
    }

    public void Approve(Guid adminId, Guid complexId, DateTimeOffset now)
    {
        Decide(ApplicationStatus.Approved, adminId, now);
        RejectReason = null;
        RejectMessage = null;
        ComplexId = complexId;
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
    DirectorId,
    Lease,
    Photo,
}

/// <summary>A file in the storage. <see cref="StorageKey"/> never leaves the server.</summary>
internal sealed class ApplicationFile
{
    public const int MaxPhotos = 10;
    public const int MaxBytes = 10 * 1024 * 1024;

    public static readonly FileKind[] Documents = [FileKind.Registration, FileKind.DirectorId, FileKind.Lease];

    public Guid Id { get; init; }

    public Guid ApplicationId { get; init; }

    public FileKind Kind { get; init; }

    public string Name { get; init; } = null!;

    public string ContentType { get; init; } = null!;

    public int SizeBytes { get; init; }

    public string StorageKey { get; init; } = null!;

    public DateTimeOffset UploadedAt { get; init; }
}

/// <summary>The type of a file by its first bytes: the name and the header sent by the client prove nothing.</summary>
internal static class FileType
{
    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";

    public static string? Detect(ReadOnlySpan<byte> content) =>
        content.StartsWith("%PDF-"u8) ? Pdf
        : content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? Jpeg
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? Png
        : null;
}
