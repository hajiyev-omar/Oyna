using System.Text.Json;
using Fields.Domain;
using Fields.Features;
using Microsoft.EntityFrameworkCore;

namespace Fields.Data;

/// <summary>
/// Three approved complexes with seven fields for local work, one of them switched off. Fixed ids: running it again adds nothing. They are older
/// than the bookings of the seed, so those days were for sale.
/// </summary>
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

    private const int DaysOfBookings = 180;
    private const int Age = 200;

    private static readonly Guid SecondComplex = Guid.Parse("5eed0000-0000-4000-8000-000000000002");
    private static readonly Guid SwitchedOffField = Guid.Parse("5eed0000-0000-4000-8000-000000000203");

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
                complexId, ownerId, applicationId: null, form, now.AddDays(-Age), fieldIds.Select(Guid.Parse).ToArray()));
        }

        await db.SaveChangesAsync(cancellationToken);
        await MakeOlderAsync(db, now, cancellationToken);
        await AddSwitchedOffFieldAsync(db, ownerId, now, cancellationToken);
    }

    /// <summary>For a database that was filled when the seed had bookings of two months only. Its logs still begin where they did.</summary>
    private static async Task MakeOlderAsync(FieldsDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (latest, created) = (now.AddDays(-DaysOfBookings), now.AddDays(-Age));
        var complexIds = Complexes.Select(c => Guid.Parse(c.Id)).ToList();
        var fieldIds = Complexes.SelectMany(c => c.FieldIds).Select(Guid.Parse).ToList();
        await db.Complexes.Where(c => complexIds.Contains(c.Id) && c.CreatedAt > latest)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.CreatedAt, created), cancellationToken);
        await db.Fields.Where(f => fieldIds.Contains(f.Id) && f.CreatedAt > latest)
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.CreatedAt, created), cancellationToken);
    }

    /// <summary>Once: whoever switches it on in a demo finds it as they left it.</summary>
    private static async Task AddSwitchedOffFieldAsync(
        FieldsDbContext db, Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Fields.AnyAsync(f => f.Id == SwitchedOffField, cancellationToken))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await ComplexLock.ByIdAsync(db, SecondComplex, cancellationToken);
        var position = await db.Fields.Where(f => f.ComplexId == SecondComplex).MaxAsync(f => f.Position, cancellationToken) + 1;
        var hours = await db.OpeningHours.AsNoTracking().Where(h => h.ComplexId == SecondComplex).ToListAsync(cancellationToken);
        var look = new FieldLook("Meydança №3", "5x5", "ArtificialGrass", Indoor: false, 40, 20);
        var field = Field.Create(SwitchedOffField, SecondComplex, position, look, now);
        field.Change(look, isActive: false);
        db.Fields.Add(field);
        db.HourPrices.AddRange(hours.Select(h => new HourPrice
        {
            FieldId = field.Id, Day = h.Day, FromMinute = h.OpensAt, ToMinute = h.ClosesAt, PricePerHourMinor = 5000,
        }));
        db.OwnerActions.AddRange(
            Log(OwnerActionType.FieldAdded, JsonSerializer.Serialize(look, JsonSerializerOptions.Web)), Log(OwnerActionType.FieldSwitchedOff));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        OwnerAction Log(OwnerActionType action, string? after = null) => new()
        {
            Id = Guid.NewGuid(), OwnerId = ownerId, Action = action, ComplexId = SecondComplex, FieldId = SwitchedOffField, After = after, At = now,
        };
    }
}
