using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.Infrastructure.Statements;

/// <summary>
/// Reads CSV exports with a header row. The delimiter (',', ';' or tab) is detected and column names are matched
/// against English and Spanish aliases, so files such as "Fecha;Importe;Concepto" work without configuration.
/// </summary>
internal static class CsvStatementParser
{
    private const int MaxReportedErrors = 20;

    private static readonly Dictionary<Column, string[]> Aliases = new()
    {
        [Column.BookingDate] = ["bookingdate", "date", "fecha", "fechaoperacion", "fechacontable", "fechavalor"],
        [Column.Amount] = ["amount", "importe", "cantidad"],
        [Column.Currency] = ["currency", "divisa", "moneda"],
        [Column.CounterpartyName] = ["counterpartyname", "counterparty", "payer", "ordenante", "nombreordenante", "nombre"],
        [Column.CounterpartyIban] = ["counterpartyiban", "iban", "ibanordenante", "cuentaordenante"],
        [Column.RemittanceInfo] = ["remittanceinfo", "remittance", "description", "concepto", "descripcion"],
        [Column.BankReference] = ["reference", "bankreference", "referencia"],
    };

    private enum Column
    {
        BookingDate,
        Amount,
        Currency,
        CounterpartyName,
        CounterpartyIban,
        RemittanceInfo,
        BankReference,
    }

    public static IReadOnlyList<ParsedTransaction> Parse(string content)
    {
        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            DetectDelimiter = true,
            DetectDelimiterValues = [",", ";", "\t"],
            TrimOptions = TrimOptions.Trim,
            BadDataFound = null,
            MissingFieldFound = null,
        };

        using var reader = new StringReader(content);
        using var csv = new CsvReader(reader, configuration);

        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is not { Length: > 0 } header)
        {
            throw new StatementParseException("The CSV file is empty.");
        }

        var columns = MapColumns(header);
        var transactions = new List<ParsedTransaction>();
        var errors = new List<string>();

        while (csv.Read())
        {
            var line = csv.Parser.RawRow;
            if (TryParseRow(csv, columns, line, out var transaction, out var error))
            {
                transactions.Add(transaction);
            }
            else if (errors.Count < MaxReportedErrors)
            {
                errors.Add(error);
            }
        }

        if (errors.Count > 0)
        {
            throw new StatementParseException(errors);
        }

        return transactions.Count > 0
            ? transactions
            : throw new StatementParseException("The CSV file has a header but no transactions.");
    }

    private static Dictionary<Column, int> MapColumns(string[] header)
    {
        var normalized = header.Select(NormalizeHeader).ToArray();
        var columns = new Dictionary<Column, int>();
        foreach (var (column, aliases) in Aliases)
        {
            var index = Array.FindIndex(normalized, h => aliases.Contains(h));
            if (index >= 0)
            {
                columns[column] = index;
            }
        }

        var missing = new[] { Column.BookingDate, Column.Amount }.Where(c => !columns.ContainsKey(c)).ToList();
        return missing.Count == 0
            ? columns
            : throw new StatementParseException(
                $"Missing required column(s): {string.Join(", ", missing)}. Found: {string.Join(", ", header)}.");
    }

    private static bool TryParseRow(
        CsvReader csv,
        Dictionary<Column, int> columns,
        long line,
        [NotNullWhen(true)] out ParsedTransaction? transaction,
        out string error)
    {
        transaction = null;
        error = string.Empty;

        string? Field(Column column) =>
            columns.TryGetValue(column, out var index) && csv.TryGetField<string>(index, out var value) &&
            !string.IsNullOrWhiteSpace(value)
                ? value
                : null;

        var rawDate = Field(Column.BookingDate);
        if (!DateParser.TryParse(rawDate, out var bookingDate))
        {
            error = $"Line {line}: invalid booking date '{rawDate}'.";
            return false;
        }

        var rawAmount = Field(Column.Amount);
        if (!AmountParser.TryParse(rawAmount, out var amount))
        {
            error = $"Line {line}: invalid amount '{rawAmount}'.";
            return false;
        }

        if (amount == 0m)
        {
            error = $"Line {line}: amount cannot be zero.";
            return false;
        }

        var currency = Field(Column.Currency)?.ToUpperInvariant() ?? Currency.Euro;
        if (currency != Currency.Euro)
        {
            error = $"Line {line}: unsupported currency '{currency}' (only {Currency.Euro}).";
            return false;
        }

        transaction = new ParsedTransaction(
            bookingDate,
            amount,
            currency,
            Field(Column.CounterpartyName),
            Field(Column.CounterpartyIban),
            Field(Column.RemittanceInfo),
            Field(Column.BankReference));
        return true;
    }

    private static string NormalizeHeader(string header)
    {
        var decomposed = header.Normalize(NormalizationForm.FormD);
        return new string(decomposed
            .Where(char.IsAsciiLetterOrDigit)
            .Select(char.ToLowerInvariant)
            .ToArray());
    }
}
