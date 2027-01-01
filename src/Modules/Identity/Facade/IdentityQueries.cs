using Common.Text;
using Identity.Contracts;
using Identity.Data;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Identity.Facade;

internal sealed class IdentityQueries(IdentityDbContext db, TimeProvider clock) : IIdentityQueries
{
    public Task<bool> IsSessionCurrentAsync(Guid userId, int sessionVersion, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking()
            .Where(User.NotBlockedAt(clock.GetUtcNow()))
            .AnyAsync(u => u.Id == userId && u.SessionVersion == sessionVersion, cancellationToken);

    public Task<string?> GetPhoneAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Phone).SingleOrDefaultAsync(cancellationToken);

    public async Task<string?> GetMaskedPhoneAsync(Guid userId, CancellationToken cancellationToken) =>
        await GetPhoneAsync(userId, cancellationToken) is { } phone ? Phone.MaskForAdmin(phone) : null;

    public async Task<IReadOnlySet<Guid>> FindBlockedAtAsync(
        IReadOnlyCollection<Guid> userIds, DateTimeOffset at, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(User.BlockedAtTime(at))
            .Where(u => userIds.Contains(u.Id) && u.BlockedAt <= at)
            .Select(u => u.Id)
            .ToHashSetAsync(cancellationToken);

    public async Task<SmsStats> GetSmsStatsAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var (from, to) = (BakuTime.DayStart(day), BakuTime.DayStart(day.AddDays(1)));
        var codes = db.OtpCodes.Where(c => c.CreatedAt >= from && c.CreatedAt < to);

        // Confirmed first: a code entered between the two queries must not make it larger than sent.
        var confirmed = await codes.CountAsync(c => c.VerifiedAt != null, cancellationToken);
        return new SmsStats(await codes.CountAsync(cancellationToken), confirmed);
    }
}
