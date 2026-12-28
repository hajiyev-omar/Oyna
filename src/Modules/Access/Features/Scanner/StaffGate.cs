using Access.Data;
using Access.Domain;
using Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>
/// Who the caller works for. Read on every request, so a removed person is out at once whatever the token says. The first
/// request ties the assignment to the account; until then only the number is known.
/// </summary>
internal sealed class StaffGate(AccessDbContext db, IIdentityQueries identity, TimeProvider clock)
{
    private static readonly TimeSpan ActivityStep = TimeSpan.FromMinutes(1);

    public async Task<Result<StaffMember>> RequireAsync(Guid userId, Guid complexId, CancellationToken cancellationToken) =>
        await FindAsync(userId, complexId, cancellationToken) is { } member ? member : AccessErrors.NotYourComplex;

    public async Task<IReadOnlyList<StaffMember>> AllOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        await BindAsync(userId, cancellationToken);
        return await db.Staff.AsNoTracking().WorkingAs(userId, phone: null).ToListAsync(cancellationToken);
    }

    private async Task<StaffMember?> FindAsync(Guid userId, Guid complexId, CancellationToken cancellationToken)
    {
        var mine = db.Staff.AsNoTracking().WorkingAs(userId, phone: null).Where(s => s.ComplexId == complexId);
        var member = await mine.FirstOrDefaultAsync(cancellationToken);
        if (member is null)
        {
            await BindAsync(userId, cancellationToken);
            member = await mine.FirstOrDefaultAsync(cancellationToken);
        }

        if (member is not null)
        {
            var now = clock.GetUtcNow();
            await db.Staff
                .Where(s => s.Id == member.Id && (s.LastActiveAt == null || s.LastActiveAt < now - ActivityStep))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.LastActiveAt, now), cancellationToken);
        }

        return member;
    }

    private async Task BindAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await identity.GetPhoneAsync(userId, cancellationToken) is { } phone)
        {
            await db.Staff
                .Where(s => s.Phone == phone && s.UserId == null && s.RemovedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.UserId, userId), cancellationToken);
        }
    }
}
