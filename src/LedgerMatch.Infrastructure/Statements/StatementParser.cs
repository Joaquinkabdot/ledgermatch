using System.Text;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.Infrastructure.Statements;

public sealed record ParsedStatement(StatementFormat Format, IReadOnlyList<ParsedTransaction> Transactions);

/// <summary>Detects the statement format and delegates to the matching parser.</summary>
public sealed class StatementParser
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public ParsedStatement Parse(string fileName, ReadOnlyMemory<byte> content)
    {
        if (content.IsEmpty)
        {
            throw new StatementParseException("The file is empty.");
        }

        if (DetectFormat(fileName, content.Span) == StatementFormat.Camt053)
        {
            using var stream = new MemoryStream(content.ToArray(), writable: false);
            return new ParsedStatement(StatementFormat.Camt053, Camt053StatementParser.Parse(stream));
        }

        return new ParsedStatement(StatementFormat.Csv, CsvStatementParser.Parse(Decode(content.Span)));
    }

    internal static StatementFormat DetectFormat(string fileName, ReadOnlySpan<byte> content)
    {
        if (fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            return StatementFormat.Camt053;
        }

        var text = content[..Math.Min(content.Length, 64)];
        if (text.StartsWith(Encoding.UTF8.Preamble))
        {
            text = text[Encoding.UTF8.Preamble.Length..];
        }

        var firstNonBlank = text.IndexOfAnyExcept(" \t\r\n"u8);
        return firstNonBlank >= 0 && text[firstNonBlank] == (byte)'<' ? StatementFormat.Camt053 : StatementFormat.Csv;
    }

    /// <summary>UTF-8 (with or without BOM) when valid; otherwise Latin-1, which many Spanish banks still use.</summary>
    internal static string Decode(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(Encoding.UTF8.Preamble))
        {
            content = content[Encoding.UTF8.Preamble.Length..];
        }

        try
        {
            return StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }
}
