using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LedgerMatch.Domain.Invoices;

/// <summary>
/// Invoice numbers follow the Spanish "year/sequence" convention, e.g. <c>2026/0042</c>.
/// The canonical form keeps the year and zero-pads the sequence to four digits.
/// </summary>
public readonly partial record struct InvoiceNumber(int Year, int Sequence)
{
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}/{Sequence:D4}");

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceNumber number)
    {
        number = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var match = Pattern().Match(value.Trim());
        if (!match.Success)
        {
            return false;
        }

        var year = int.Parse(match.Groups["year"].ValueSpan, CultureInfo.InvariantCulture);
        var sequence = int.Parse(match.Groups["seq"].ValueSpan, CultureInfo.InvariantCulture);
        if (sequence == 0)
        {
            return false;
        }

        number = new InvoiceNumber(year, sequence);
        return true;
    }

    public static InvoiceNumber Parse(string value) =>
        TryParse(value, out var number)
            ? number
            : throw new FormatException($"'{value}' is not a valid invoice number (expected YYYY/NNNN).");

    [GeneratedRegex(@"^(?<year>20\d{2})/(?<seq>\d{1,6})$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
