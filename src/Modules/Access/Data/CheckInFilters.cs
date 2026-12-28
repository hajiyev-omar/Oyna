using Access.Domain;
using Microsoft.EntityFrameworkCore;

namespace Access.Data;

internal static class CheckInFilters
{
    /// <summary>The first and only counted entry of every player.</summary>
    public static IQueryable<CheckIn> Entries(this IQueryable<CheckIn> checkIns) =>
        checkIns.AsNoTracking().Where(c => c.Status == CheckInStatus.Confirmed && !c.IsRepeat);

    public static IQueryable<CheckIn> EntriesOf(this IQueryable<CheckIn> checkIns, Guid bookingId) =>
        checkIns.Entries().Where(c => c.BookingId == bookingId);
}
