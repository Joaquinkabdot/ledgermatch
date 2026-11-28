using System.Globalization;
using System.Text.RegularExpressions;

namespace LedgerMatch.Domain.Text;

/// <summary>An invoice reference found in free text. <see cref="Year"/> is null for short forms like "INV-42".</summary>
public readonly record struct InvoiceReference(int? Year, int Sequence)
{
    public bool IsFullyQualified => Year is not null;
}

/// <summary>
/// Finds invoice references in noisy remittance information, e.g. "PAGO FRA 2026/0042", "Factura nº 42",
/// "INV-2026-0042 y 2026-0043" or "fras. 41, 42 y 43".
/// </summary>
public static partial class InvoiceReferenceExtractor
{
    public static IReadOnlyList<InvoiceReference> Extract(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var folded = TextFolding.FoldToUpperAscii(text);
        var references = new List<InvoiceReference>();

        // 1) Fully qualified "YYYY/N": remove each hit so the short-form pass cannot read the year as a sequence.
        var remaining = FullReference().Replace(folded, match =>
        {
            references.Add(new InvoiceReference(ParseInt(match.Groups["year"].Value), ParseInt(match.Groups["seq"].Value)));
            return " ";
        });

        // 2) Short forms that need a keyword: "INV-42", "FRA 42", "FACTURA Nº 42", "FRAS 41, 42 Y 43".
        foreach (Match match in ShortReference().Matches(remaining))
        {
            references.AddRange(match.Groups["seq"].Captures.Select(c => new InvoiceReference(null, ParseInt(c.Value))));
        }

        return references.Where(r => r.Sequence > 0).Distinct().ToList();
    }

    private static int ParseInt(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);

    // Dots are not separators (2026.50 is an amount); dates such as 2026-11-28 or 28/11/2026 are excluded by the look-arounds.
    [GeneratedRegex(
        @"(?<![0-9])(?<![0-9][/\-.])(?<year>20[0-9]{2}) ?[/\-] ?(?<seq>[0-9]{1,6})(?![0-9])(?![/\-.][0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex FullReference();

    [GeneratedRegex(
        @"\b(?:INVOICES?|INV|FACTURAS?|FACT|FRAS?|FAC|FTRA|F)(?![A-Z])[ .#:\-º°]*(?:(?:N|NO|NUM|NRO)\b[ .#:\-º°]*|Nº ?|N° ?)?(?<seq>[0-9]{1,6})(?:(?: ?, ?| Y | AND | ?& ?| ?\+ ?)(?<seq>[0-9]{1,6}))*(?![0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShortReference();
}
