using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Data;

/// <summary>Three approved complexes with six fields for local work. Fixed ids: running it again adds nothing.</summary>
internal static class DevelopmentSeed
{
    private static readonly (string Id, string[] FieldIds, ApplicationForm Form)[] Complexes =
    [
        ("5eed0000-0000-4000-8000-000000000001",
            ["5eed0000-0000-4000-8000-000000000101", "5eed0000-0000-4000-8000-000000000102", "5eed0000-0000-4000-8000-000000000103"],
            new ApplicationForm(
                "Yasamal Arena MMC", "1400000001", "Test Owner", "Yasamal Arena", "Şərifzadə küç. 12", "Yasamal",
                40.3893, 49.8076, ["Shower", "Parking", "Lighting", "ChangingRoom"], "08:00", "24:00",
                [
                    new FieldForm("Meydança №1", "5x5", "ArtificialGrass", true, 40, 20, 6000),
                    new FieldForm("Meydança №2", "5x5", "ArtificialGrass", true, 40, 20, 5500),
                    new FieldForm("Meydança №3", "7x7", "ArtificialGrass", false, 60, 40, 8000),
                ])),
        ("5eed0000-0000-4000-8000-000000000002",
            ["5eed0000-0000-4000-8000-000000000201", "5eed0000-0000-4000-8000-000000000202"],
            new ApplicationForm(
                "Yasamal Arena MMC", "1400000001", "Test Owner", "Nəsimi Park", "Səməd Vurğun küç. 41", "Nəsimi",
                40.3855, 49.8422, ["Lighting", "Cafe"], "10:00", "02:00",
                [
                    new FieldForm("Meydança №1", "6x6", "ArtificialGrass", false, 50, 30, 5500),
                    new FieldForm("Meydança №2", "5x5", "ArtificialGrass", false, 40, 20, 5000),
                ])),
        ("5eed0000-0000-4000-8000-000000000003",
            ["5eed0000-0000-4000-8000-000000000301"],
            new ApplicationForm(
                "Yasamal Arena MMC", "1400000001", "Test Owner", "Xətai Sport", "Babək pr. 58", "Xətai",
                40.3777, 49.8920, ["Parking", "Stands"], "09:00", "23:00",
                [new FieldForm("Meydança №1", "11x11", "NaturalGrass", false, 100, 64, 12000)])),
    ];

    public static async Task RunAsync(FieldsDbContext db, Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var (id, fieldIds, form) in Complexes)
        {
            var complexId = Guid.Parse(id);
            if (await db.Complexes.AnyAsync(c => c.Id == complexId, cancellationToken))
            {
                continue;
            }

            db.Complexes.Add(Complex.Create(
                complexId, ownerId, applicationId: null, form, now, fieldIds.Select(Guid.Parse).ToArray()));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
