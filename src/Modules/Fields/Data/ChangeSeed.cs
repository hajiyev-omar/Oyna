using Common.Files;
using Fields.Domain;
using Fields.Features;
using Microsoft.EntityFrameworkCore;

namespace Fields.Data;

/// <summary>
/// Two changes that wait for a decision on A-03: another address of one complex, another name and cover photo of another one. When one is
/// decided, the next run sends a new one that goes the other way, so a demo always has both.
/// </summary>
internal static class ChangeSeed
{
    private static readonly Guid WithNewAddress = Guid.Parse("5eed0000-0000-4000-8000-000000000002");
    private static readonly Guid WithNewPhoto = Guid.Parse("5eed0000-0000-4000-8000-000000000003");

    private static readonly string[] Addresses = ["Səməd Vurğun küç. 43", "Səməd Vurğun küç. 41"];
    private static readonly string[] Names = ["Xətai Sport Mərkəzi", "Xətai Sport"];

    public static async Task RunAsync(FieldsDbContext db, IFileStorage storage, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await SendAsync(WithNewAddress, now.AddHours(-5), look => Task.FromResult(look with { Address = Other(Addresses, look.Address) }));
        await SendAsync(WithNewPhoto, now.AddHours(-2), async look =>
        {
            var photoId = Guid.NewGuid();
            var key = await SaveAsync(photoId, 2 + (now.DayOfYear % 5));
            db.PhotoUploads.Add(new PhotoUpload
            {
                Id = photoId, ComplexId = WithNewPhoto, StorageKey = key, ContentType = FileType.Png, UploadedAt = now.AddHours(-2),
            });
            return look with { Name = Other(Names, look.Name), PhotoIds = [photoId] };
        });

        async Task SendAsync(Guid complexId, DateTimeOffset at, Func<ComplexLook, Task<ComplexLook>> change)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = (await ComplexLock.ByIdAsync(db, complexId, cancellationToken))!;
            if (await db.ComplexChanges.AnyAsync(c => c.ComplexId == complexId && c.Status == ChangeStatus.Waiting, cancellationToken))
            {
                return;
            }

            await db.Entry(complex).Collection(c => c.Photos).LoadAsync(cancellationToken);
            if (complexId == WithNewPhoto && complex.Photos.Count == 0)
            {
                // The one that players see until the approval.
                var photoId = Guid.NewGuid();
                db.ComplexPhotos.Add(new ComplexPhoto
                {
                    Id = photoId, ComplexId = complexId, Position = 0, StorageKey = await SaveAsync(photoId, 0), ContentType = FileType.Png,
                });
                await db.SaveChangesAsync(cancellationToken);
            }

            var visible = complex.Look();
            var sent = ComplexChange.Send(Guid.NewGuid(), complexId, visible, await change(visible), at);
            db.ComplexChanges.Add(sent);
            db.OwnerActions.Add(new OwnerAction
            {
                Id = Guid.NewGuid(), OwnerId = complex.OwnerId, Action = OwnerActionType.ChangeSent, ComplexId = complexId, ChangeId = sent.Id, At = at,
            });
            complex.SettingsSaved();
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        async Task<string> SaveAsync(Guid photoId, int picture)
        {
            var key = $"complexes/{WithNewPhoto}/{photoId}";
            await storage.SaveAsync(key, ApplicationSeed.FieldPicture(picture), FileType.Png, cancellationToken);
            return key;
        }
    }

    private static string Other(string[] texts, string visible) => texts.First(t => t != visible);
}
