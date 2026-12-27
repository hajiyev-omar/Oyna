using Community.Domain;

namespace Community.Features.Admin;

internal sealed record ReasonCount(string Reason, int Count)
{
    /// <summary>The most common first. Equal ones in the order of <see cref="ComplaintReason"/>.</summary>
    public static List<ReasonCount> Of(IEnumerable<ComplaintReason> reasons) =>
        [.. reasons.GroupBy(r => r).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => new ReasonCount(g.Key.ToString(), g.Count()))];
}
