using System.Globalization;
using System.Text;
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

        var pdf = SamplePdf();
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

    /// <summary>One page with a line of text, so that the viewer of the admin panel has something to open.</summary>
    private static byte[] SamplePdf()
    {
        const string text = "BT /F1 24 Tf 72 760 Td (Test registration certificate) Tj ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {text.Length} >>\nstream\n{text}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];

        var pdf = new StringBuilder("%PDF-1.4\n");
        var table = new StringBuilder("0000000000 65535 f \n");
        for (var i = 0; i < objects.Length; i++)
        {
            table.Append(CultureInfo.InvariantCulture, $"{pdf.Length:D10} 00000 n \n");
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var start = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n{table}");
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
