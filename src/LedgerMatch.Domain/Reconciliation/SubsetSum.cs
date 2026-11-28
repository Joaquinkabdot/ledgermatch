namespace LedgerMatch.Domain.Reconciliation;

public static class SubsetSum
{
    /// <summary>
    /// Finds index combinations of <paramref name="values"/> (all positive) that add up exactly to
    /// <paramref name="target"/>, using between <paramref name="minItems"/> and <paramref name="maxItems"/> items.
    /// Smaller combinations come first and the search stops after <paramref name="maxSolutions"/> hits, so the
    /// cost is bounded by C(n, minItems..maxItems) regardless of the data.
    /// </summary>
    public static IReadOnlyList<int[]> FindExact(
        IReadOnlyList<decimal> values,
        decimal target,
        int minItems,
        int maxItems,
        int maxSolutions)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minItems, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxItems, minItems);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSolutions, 1);

        var solutions = new List<int[]>();
        var current = new List<int>(maxItems);

        for (var size = minItems; size <= Math.Min(maxItems, values.Count) && solutions.Count < maxSolutions; size++)
        {
            Search(start: 0, size, remaining: target);
        }

        return solutions;

        void Search(int start, int size, decimal remaining)
        {
            if (current.Count == size)
            {
                if (remaining == 0m)
                {
                    solutions.Add([.. current]);
                }

                return;
            }

            var slotsLeft = size - current.Count;
            for (var i = start; i <= values.Count - slotsLeft && solutions.Count < maxSolutions; i++)
            {
                if (values[i] > remaining)
                {
                    continue;
                }

                current.Add(i);
                Search(i + 1, size, remaining - values[i]);
                current.RemoveAt(current.Count - 1);
            }
        }
    }
}
