using System.Globalization;
using System.Text;

namespace LedgerMatch.Domain.Text;

internal static class TextFolding
{
    /// <summary>Upper-cases and strips diacritics: "Peña Ñúñez" becomes "PENA NUNEZ".</summary>
    public static string FoldToUpperAscii(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToUpperInvariant(ch));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
