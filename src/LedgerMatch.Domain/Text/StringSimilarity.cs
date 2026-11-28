namespace LedgerMatch.Domain.Text;

public static class StringSimilarity
{
    private const double WinklerPrefixScale = 0.1;
    private const int WinklerMaxPrefix = 4;

    /// <summary>
    /// Similarity of two already normalized names in [0, 1]: the best of Jaro-Winkler on the raw string and on
    /// the alphabetically sorted tokens, so word order ("PENA CONSTRUCCIONES") does not matter.
    /// </summary>
    public static decimal NameSimilarity(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            return 0m;
        }

        var direct = JaroWinkler(left, right);
        var sorted = JaroWinkler(SortTokens(left), SortTokens(right));
        return decimal.Round((decimal)Math.Max(direct, sorted), 3);
    }

    public static double JaroWinkler(string left, string right)
    {
        var jaro = Jaro(left, right);
        var prefix = 0;
        var maxPrefix = Math.Min(WinklerMaxPrefix, Math.Min(left.Length, right.Length));
        while (prefix < maxPrefix && left[prefix] == right[prefix])
        {
            prefix++;
        }

        return jaro + (prefix * WinklerPrefixScale * (1 - jaro));
    }

    public static double Jaro(string left, string right)
    {
        if (left.Length == 0 && right.Length == 0)
        {
            return 1;
        }

        if (left.Length == 0 || right.Length == 0)
        {
            return 0;
        }

        var window = Math.Max(0, (Math.Max(left.Length, right.Length) / 2) - 1);
        var leftMatched = new bool[left.Length];
        var rightMatched = new bool[right.Length];
        var matches = 0;

        for (var i = 0; i < left.Length; i++)
        {
            var start = Math.Max(0, i - window);
            var end = Math.Min(right.Length - 1, i + window);
            for (var j = start; j <= end; j++)
            {
                if (!rightMatched[j] && left[i] == right[j])
                {
                    leftMatched[i] = rightMatched[j] = true;
                    matches++;
                    break;
                }
            }
        }

        if (matches == 0)
        {
            return 0;
        }

        var transpositions = 0;
        var k = 0;
        for (var i = 0; i < left.Length; i++)
        {
            if (!leftMatched[i])
            {
                continue;
            }

            while (!rightMatched[k])
            {
                k++;
            }

            if (left[i] != right[k])
            {
                transpositions++;
            }

            k++;
        }

        double m = matches;
        return ((m / left.Length) + (m / right.Length) + ((m - (transpositions / 2.0)) / m)) / 3.0;
    }

    private static string SortTokens(string value) =>
        string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
}
