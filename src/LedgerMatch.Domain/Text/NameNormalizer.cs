using System.Text.RegularExpressions;

namespace LedgerMatch.Domain.Text;

/// <summary>
/// Normalizes company and person names so that "Construcciones Peña, S.L." and "CONSTRUCCIONES PENA SL"
/// compare equal: upper case, no accents, no punctuation and no trailing legal-form suffix.
/// </summary>
public static partial class NameNormalizer
{
    private static readonly HashSet<string> LegalSuffixes = new(StringComparer.Ordinal)
    {
        "SL", "SLU", "SLL", "SLP", "SA", "SAU", "SC", "SCP", "CB", "SCOOP", "COOP",
        "LTD", "LIMITED", "LLC", "INC", "GMBH", "SARL", "SRL", "SPA", "BV", "NV", "PLC",
    };

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        // Dots are dropped (not turned into spaces) so that "S.L." becomes "SL".
        var folded = TextFolding.FoldToUpperAscii(name).Replace(".", string.Empty, StringComparison.Ordinal);
        folded = LongLegalForms().Replace(folded, " ");
        folded = NonAlphanumeric().Replace(folded, " ");

        var tokens = folded.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        MergeTrailingInitials(tokens);
        while (tokens.Count > 1 && LegalSuffixes.Contains(tokens[^1]))
        {
            tokens.RemoveAt(tokens.Count - 1);
        }

        return string.Join(' ', tokens);
    }

    /// <summary>"... S L" (from "S. L.") becomes "... SL" so it can be recognised as a legal suffix.</summary>
    private static void MergeTrailingInitials(List<string> tokens)
    {
        var first = tokens.Count;
        while (first > 1 && tokens[first - 1].Length == 1)
        {
            first--;
        }

        if (tokens.Count - first < 2)
        {
            return;
        }

        var merged = string.Concat(tokens.Skip(first));
        tokens.RemoveRange(first, tokens.Count - first);
        tokens.Add(merged);
    }

    [GeneratedRegex(@"\bSOCIEDAD (LIMITADA|ANONIMA)( UNIPERSONAL)?\b", RegexOptions.CultureInvariant)]
    private static partial Regex LongLegalForms();

    [GeneratedRegex(@"[^A-Z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonAlphanumeric();
}
