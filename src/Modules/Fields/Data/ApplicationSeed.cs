using Common.Files;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Data;

/// <summary>
/// Two complete applications that wait for a decision on A-03. Somebody who has an application, also a decided one, gets no other.
/// </summary>
internal static class ApplicationSeed
{
    private static readonly ApplicationForm[] Forms =
    [
        new("Test Badamdar MMC", "1400000003", "Test Applicant", "Badamdar Futbol", "Badamdar şossesi 24", "Səbail",
            40.3412, 49.8071, ["Shower", "Parking", "Lighting"], "09:00", "24:00",
            [
                new FieldForm("Meydança №1", "5x5", "ArtificialGrass", true, 40, 20, 5000),
                new FieldForm("Meydança №2", "7x7", "ArtificialGrass", false, 60, 40, 7500),
            ]),
        new("Test Bilgəh MMC", "1400000004", "Test Applicant", "Bilgəh Sahil", "Sahil küç. 7", "Sabunçu",
            40.5731, 50.0412, ["Cafe", "Stands"], "10:00", "23:00",
            [new FieldForm("Meydança №1", "6x6", "ArtificialGrass", false, 50, 30, 4500)]),
    ];

    private static readonly (FileKind Kind, string Name, string Title)[] Documents =
    [
        (FileKind.Registration, "test_qeydiyyat.pdf", "Test registration certificate"),
        (FileKind.DirectorId, "test_direktor.pdf", "Test identity card"),
        (FileKind.Lease, "test_icare.pdf", "Test lease contract"),
    ];

    public static async Task RunAsync(
        FieldsDbContext db, IFileStorage storage, IReadOnlyList<Guid> applicantIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        for (var i = 0; i < Forms.Length; i++)
        {
            var applicantId = applicantIds[i];
            if (await db.Applications.AnyAsync(a => a.ApplicantId == applicantId, cancellationToken))
            {
                continue;
            }

            var id = Guid.Parse($"5eed0000-0000-4000-8000-{2001 + i:D12}");
            var sentAt = now.AddHours(-3 - (20 * i));
            var application = FieldApplication.Start(id, applicantId, Forms[i], sentAt.AddHours(-1));
            application.Submit(sentAt);
            db.Applications.Add(application);
            foreach (var (kind, name, title) in Documents)
            {
                await AddAsync(kind, name, FileType.Pdf, SampleFiles.Pdf(title));
            }

            await AddAsync(FileKind.Photo, "test_meydanca.png", FileType.Png, FieldPicture(i));
            await db.SaveChangesAsync(cancellationToken);

            async Task AddAsync(FileKind kind, string name, string type, byte[] content)
            {
                var fileId = Guid.Parse($"5eed0000-0000-4000-8000-{((2001 + i) * 1000L) + (int)kind:D12}");
                var key = $"applications/{id}/{fileId}";
                await storage.SaveAsync(key, content, type, cancellationToken);
                db.ApplicationFiles.Add(new ApplicationFile
                {
                    Id = fileId,
                    ApplicationId = id,
                    Kind = kind,
                    Name = name,
                    ContentType = type,
                    SizeBytes = content.Length,
                    StorageKey = key,
                    UploadedAt = sentAt.AddMinutes(-30),
                });
            }
        }
    }

    /// <summary>A pitch from above: stripes of grass, the border, the middle line and the circle.</summary>
    private static byte[] FieldPicture(int index)
    {
        const int width = 960, height = 540, margin = 40, line = 4;
        return SampleFiles.Png(width, height, (x, y) =>
        {
            var fromCenter = Math.Sqrt(Math.Pow(x - (width / 2), 2) + Math.Pow(y - (height / 2), 2));
            var isInside = x is >= margin and < width - margin && y is >= margin and < height - margin;
            var isLine = isInside
                && (x < margin + line || x >= width - margin - line || y < margin + line || y >= height - margin - line
                    || Math.Abs(x - (width / 2)) < line / 2 || Math.Abs(fromCenter - 70) < line / 2);
            return isLine ? ((byte)245, (byte)245, (byte)240)
                : (x / 60 % 2) == 0 ? ((byte)(38 + (index * 20)), (byte)126, (byte)66)
                : ((byte)(46 + (index * 20)), (byte)142, (byte)76);
        });
    }
}
