using Common.Files;
using Companies.Domain;
using Microsoft.EntityFrameworkCore;

namespace Companies.Data;

/// <summary>One application waiting for a decision on A-06. A user has one application, so running it again adds nothing.</summary>
internal static class DevelopmentSeed
{
    private static readonly Guid ApplicationId = Guid.Parse("5eed0000-0000-4000-8000-000000001001");
    private static readonly Guid FileId = Guid.Parse("5eed0000-0000-4000-8000-000000001101");

    private static readonly CompanyForm Form = new(
        "Test Logistika MMC", "1400000002", "test-logistika.example", "Test HR", "+994500000200", "hr@test-logistika.example");

    public static async Task RunAsync(
        CompaniesDbContext db, IFileStorage storage, Guid applicantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Applications.AnyAsync(a => a.ApplicantId == applicantId, cancellationToken))
        {
            return;
        }

        var pdf = SampleFiles.Pdf("Test registration certificate");
        var key = ApplicationFile.KeyOf(ApplicationId, FileId);
        await storage.SaveAsync(key, pdf, ApplicationFile.Pdf, cancellationToken);

        var application = CompanyApplication.Start(ApplicationId, applicantId, Form, now);
        application.Submit(now);
        db.Applications.Add(application);
        db.ApplicationFiles.Add(new ApplicationFile
        {
            Id = FileId,
            ApplicationId = ApplicationId,
            Kind = FileKind.Registration,
            Name = "test_qeydiyyat.pdf",
            ContentType = ApplicationFile.Pdf,
            SizeBytes = pdf.Length,
            StorageKey = key,
            UploadedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
