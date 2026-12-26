using Access.Domain;

namespace Access.Data;

internal static class StaffFilters
{
    /// <summary>
    /// Where this person works now. The number counts only until the first use of the scanner: afterwards it may belong to
    /// somebody else.
    /// </summary>
    public static IQueryable<StaffMember> WorkingAs(this IQueryable<StaffMember> staff, Guid userId, string? phone) =>
        staff.Where(s => s.RemovedAt == null && (s.UserId == userId || (s.UserId == null && s.Phone == phone)));
}
