namespace LedgerMatch.Domain.Text;

public static class IbanNormalizer
{
    /// <summary>Returns the IBAN in electronic format ("ES91 2100-0418..." becomes "ES912100...") or null when empty.</summary>
    public static string? Normalize(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            return null;
        }

        var compact = new string(iban.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return compact.Length == 0 ? null : compact;
    }

    /// <summary>Validates structure and the ISO 13616 mod-97 check digits.</summary>
    public static bool IsValid(string? iban)
    {
        var compact = Normalize(iban);
        if (compact is null || compact.Length is < 15 or > 34 ||
            !char.IsAsciiLetterUpper(compact[0]) || !char.IsAsciiLetterUpper(compact[1]) ||
            !char.IsAsciiDigit(compact[2]) || !char.IsAsciiDigit(compact[3]) ||
            !compact.All(char.IsAsciiLetterOrDigit))
        {
            return false;
        }

        // Move the first four characters to the end and read letters as numbers (A = 10 ... Z = 35).
        var remainder = 0;
        foreach (var ch in compact[4..] + compact[..4])
        {
            var value = char.IsAsciiDigit(ch) ? ch - '0' : ch - 'A' + 10;
            remainder = value < 10 ? ((remainder * 10) + value) % 97 : ((remainder * 100) + value) % 97;
        }

        return remainder == 1;
    }
}
