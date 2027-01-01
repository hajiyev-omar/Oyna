using Common.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fields.Data;

/// <summary>Removes files of photos that nothing points to any more. Only after the commit: a row must never point to a file that is gone.</summary>
internal sealed partial class PhotoFiles(FieldsDbContext db, IFileStorage storage, ILogger<PhotoFiles> logger)
{
    /// <summary>The photos of an approved application are the same files as those of its complex, and the archive keeps them.</summary>
    public async Task RemoveAsync(IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0)
        {
            return;
        }

        try
        {
            var used = await db.ApplicationFiles.Where(f => keys.Contains(f.StorageKey)).Select(f => f.StorageKey).ToListAsync(CancellationToken.None);
            foreach (var key in keys.Except(used))
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            LogOrphans(logger, ex, keys.Count);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Some of {Count} unused photos could not be removed")]
    private static partial void LogOrphans(ILogger logger, Exception exception, int count);
}
