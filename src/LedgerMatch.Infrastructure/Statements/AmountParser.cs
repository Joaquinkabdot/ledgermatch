using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace LedgerMatch.Infrastructure.Statements;

/// <summary>
/// Parses amounts as exported by Spanish and international banks: "1.234,56", "1,234.56", "-50,00", "1234.5",
/// "(12,00)", "12,00-", "1 234,56 €". A separator followed by exactly three digits is a thousands separator,
/// one followed by one or two digits is the decimal separator; EUR amounts never have three decimals.
/// </summary>
internal static class AmountParser
{
    public static bool TryParse(string? raw, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw
            .Replace("EUR", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("€", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Trim();

        var negative = false;
        if (text.Length >= 2 && text[0] == '(' && text[^1] == ')')
        {
            negative = true;
            text = text[1..^1];
        }

        if (text.EndsWith('-'))
        {
            negative = !negative;
            text = text[..^1];
        }

        if (text.StartsWith('-') || text.StartsWith('+'))
        {
            negative ^= text[0] == '-';
            text = text[1..];
        }

        if (text.Length == 0 || !text.All(c => char.IsAsciiDigit(c) || c is '.' or ','))
        {
            return false;
        }

        if (!TryCanonicalize(text, out var canonical) ||
            !decimal.TryParse(canonical, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        amount = negative ? -value : value;
        return true;
    }

    /// <summary>Removes thousands separators and turns the decimal separator into '.'.</summary>
    private static bool TryCanonicalize(string text, [NotNullWhen(true)] out string? canonical)
    {
        canonical = null;
        var lastSeparator = text.LastIndexOfAny(['.', ',']);
        if (lastSeparator < 0)
        {
            canonical = text;
            return true;
        }

        var decimals = text.Length - lastSeparator - 1;
        var hasDecimalPart = decimals is 1 or 2;
        var integerPart = hasDecimalPart ? text[..lastSeparator] : text;
        var fractionPart = hasDecimalPart ? text[(lastSeparator + 1)..] : string.Empty;

        if (!IsValidGrouping(integerPart))
        {
            return false;
        }

        var digits = integerPart.Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
        if (digits.Length == 0)
        {
            return false;
        }

        canonical = hasDecimalPart ? $"{digits}.{fractionPart}" : digits;
        return true;
    }

    /// <summary>Thousands groups must use a single separator kind and be exactly three digits long.</summary>
    private static bool IsValidGrouping(string integerPart)
    {
        var separators = integerPart.Where(c => c is '.' or ',').Distinct().Count();
        if (separators == 0)
        {
            return true;
        }

        if (separators > 1)
        {
            return false;
        }

        var groups = integerPart.Split('.', ',');
        return groups[0].Length is >= 1 and <= 3 && groups[0][0] != '0' && groups.Skip(1).All(g => g.Length == 3);
    }
}
