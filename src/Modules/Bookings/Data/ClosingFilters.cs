using Bookings.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bookings.Data;

internal static class ClosingFilters
{
    /// <summary>
    /// The closed time of these fields that overlaps the period. Whoever takes an hour asks under the lock of the field: a closing is saved
    /// under the same one.
    /// </summary>
    public static IQueryable<Closing> ActiveIn(this IQueryable<Closing> closings, IReadOnlyCollection<Guid> fieldIds, Span time)
    {
        var period = time.ToRange();
        return closings.AsNoTracking().Where(c => c.UndoneAt == null && fieldIds.Contains(c.FieldId) && c.Period.Overlaps(period));
    }
}
