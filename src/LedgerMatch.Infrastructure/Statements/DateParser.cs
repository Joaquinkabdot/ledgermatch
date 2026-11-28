using System.Globalization;

namespace LedgerMatch.Infrastructure.Statements;

internal static class DateParser
{
    // ISO first; then day-first formats, which is what European banks export. Month-first is never guessed.
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd",
        "dd/MM/yyyy",
        "d/M/yyyy",
        "dd-MM-yyyy",
        "dd.MM.yyyy",
        "yyyyMMdd",
    ];

    public static bool TryParse(string? raw, out DateOnly date) =>
        DateOnly.TryParseExact(raw?.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
