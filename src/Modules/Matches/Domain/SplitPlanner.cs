namespace Matches.Domain;

/// <param name="Rating">The visible rating, null while the player is new.</param>
internal sealed record SplitPlayer(Guid Id, int? Rating);

internal sealed record Sides(IReadOnlyList<Guid> A, IReadOnlyList<Guid> B);

/// <summary>
/// Two even sides for M-23. New players are dealt out evenly and count as the average of the others: a better guess would
/// tell their hidden rating. Many random starts, each improved by swaps; one of the nearly best results is the answer, so
/// "Yenidən böl" shows something else.
/// </summary>
internal static class SplitPlanner
{
    private const int Starts = 30;

    /// <summary>Points of difference between the averages that nobody feels on the field.</summary>
    private const double Tolerance = 20;

    private const double DefaultRating = 1200;

    public static Sides Suggest(IReadOnlyList<SplitPlayer> players, Guid captainId, Random random)
    {
        var usual = players.Average(p => p.Rating) ?? DefaultRating;
        var plans = Enumerable.Range(0, Starts)
            .Select(_ => Improve(Deal(players, captainId, random), captainId, usual))
            .ToList();
        var best = plans.Min(p => p.Difference);
        var good = plans.Where(p => p.Difference <= best + Tolerance).ToList();
        var chosen = good[random.Next(good.Count)];
        return new Sides([.. chosen.A.Select(p => p.Id)], [.. chosen.B.Select(p => p.Id)]);
    }

    /// <summary>One by one to each side, new players first: neither all of them nor the new ones differ by more than one.</summary>
    private static (SplitPlayer[] A, SplitPlayer[] B) Deal(IReadOnlyList<SplitPlayer> players, Guid captainId, Random random)
    {
        var order = players.ToArray();
        random.Shuffle(order);
        order = [.. order.OrderBy(p => p.Rating is not null)];
        SplitPlayer[] even = [.. order.Where((_, i) => i % 2 == 0)];
        SplitPlayer[] odd = [.. order.Where((_, i) => i % 2 == 1)];
        return even.Any(p => p.Id == captainId) ? (even, odd) : (odd, even);
    }

    private static (SplitPlayer[] A, SplitPlayer[] B, double Difference) Improve(
        (SplitPlayer[] A, SplitPlayer[] B) start, Guid captainId, double usual)
    {
        var (a, b) = start;
        var difference = Difference(a, b, usual);
        while (true)
        {
            var (bestI, bestJ, best) = (-1, -1, difference);
            for (var i = 0; i < a.Length; i++)
            {
                for (var j = 0; j < b.Length; j++)
                {
                    if (a[i].Id == captainId || a[i].Rating is null != b[j].Rating is null)
                    {
                        continue;
                    }

                    (a[i], b[j]) = (b[j], a[i]);
                    var swapped = Difference(a, b, usual);
                    (a[i], b[j]) = (b[j], a[i]);
                    if (swapped < best)
                    {
                        (bestI, bestJ, best) = (i, j, swapped);
                    }
                }
            }

            if (bestI < 0)
            {
                return (a, b, difference);
            }

            (a[bestI], b[bestJ]) = (b[bestJ], a[bestI]);
            difference = best;
        }
    }

    private static double Difference(SplitPlayer[] a, SplitPlayer[] b, double usual) =>
        a.Length == 0 || b.Length == 0
            ? 0
            : Math.Abs(a.Average(p => p.Rating ?? usual) - b.Average(p => p.Rating ?? usual));
}
