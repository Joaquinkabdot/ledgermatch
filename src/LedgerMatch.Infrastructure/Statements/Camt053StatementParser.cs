using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.Infrastructure.Statements;

/// <summary>
/// Reads the subset of ISO 20022 camt.053 (bank-to-customer statement) needed for reconciliation:
/// one transaction per <c>Ntry</c>, with the related party and unstructured remittance of its first
/// <c>TxDtls</c>. Elements are matched by local name, so camt.053.001.02 to .08 namespaces are accepted.
/// </summary>
internal static class Camt053StatementParser
{
    public static IReadOnlyList<ParsedTransaction> Parse(Stream content)
    {
        var document = Load(content);
        if (document.Root?.Name.LocalName != "Document" || !document.Root.Descendants().Any(e => e.Name.LocalName == "Stmt"))
        {
            throw new StatementParseException("The XML file is not a camt.053 statement (no Document/BkToCstmrStmt/Stmt).");
        }

        var errors = new List<string>();
        var transactions = new List<ParsedTransaction>();
        var position = 0;

        foreach (var entry in document.Root.Descendants().Where(e => e.Name.LocalName == "Ntry"))
        {
            position++;
            if (TryParseEntry(entry, position, out var transaction, out var error))
            {
                transactions.Add(transaction);
            }
            else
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
            : throw new StatementParseException("The camt.053 statement contains no entries.");
    }

    private static XDocument Load(Stream content)
    {
        // DTDs are prohibited and no resolver is set: protects against XXE and entity-expansion attacks.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(content, settings);
            return XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new StatementParseException($"Invalid XML: {ex.Message}");
        }
    }

    private static bool TryParseEntry(XElement entry, int position, [NotNullWhen(true)] out ParsedTransaction? transaction, out string error)
    {
        transaction = null;
        error = string.Empty;

        var amountElement = entry.Child("Amt");
        if (amountElement is null ||
            !decimal.TryParse(amountElement.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
        {
            error = $"Entry {position}: missing or invalid Amt.";
            return false;
        }

        var direction = entry.Child("CdtDbtInd")?.Value;
        if (direction is not ("CRDT" or "DBIT"))
        {
            error = $"Entry {position}: CdtDbtInd must be CRDT or DBIT.";
            return false;
        }

        var currency = amountElement.Attribute("Ccy")?.Value ?? Currency.Euro;
        if (currency != Currency.Euro)
        {
            error = $"Entry {position}: unsupported currency '{currency}' (only {Currency.Euro}).";
            return false;
        }

        var rawDate = entry.Path("BookgDt", "Dt")?.Value ?? entry.Path("BookgDt", "DtTm")?.Value;
        if (rawDate is null || !DateOnly.TryParseExact(
                rawDate[..Math.Min(10, rawDate.Length)], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bookingDate))
        {
            error = $"Entry {position}: missing or invalid BookgDt.";
            return false;
        }

        var isCredit = direction == "CRDT";
        var details = entry.Path("NtryDtls", "TxDtls");

        // For a credit the counterparty is the debtor (who paid us); for a debit it is the creditor.
        var party = isCredit ? "Dbtr" : "Cdtr";
        var name = details?.Path("RltdPties", party, "Nm")?.Value ?? details?.Path("RltdPties", party, "Pty", "Nm")?.Value;
        var iban = details?.Path("RltdPties", party + "Acct", "Id", "IBAN")?.Value;
        var remittance = details?.Path("RmtInf") is { } remittanceInfo
            ? string.Join(' ', remittanceInfo.Elements().Where(e => e.Name.LocalName == "Ustrd").Select(e => e.Value.Trim()))
            : entry.Child("AddtlNtryInf")?.Value;
        var reference = entry.Child("AcctSvcrRef")?.Value ?? details?.Path("Refs", "EndToEndId")?.Value;

        transaction = new ParsedTransaction(
            bookingDate,
            isCredit ? amount : -amount,
            currency,
            name,
            iban,
            string.IsNullOrWhiteSpace(remittance) ? null : remittance,
            reference);
        return true;
    }

    private static XElement? Child(this XElement element, string localName) =>
        element.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static XElement? Path(this XElement element, params string[] localNames)
    {
        XElement? current = element;
        foreach (var name in localNames)
        {
            current = current?.Child(name);
        }

        return current;
    }
}
