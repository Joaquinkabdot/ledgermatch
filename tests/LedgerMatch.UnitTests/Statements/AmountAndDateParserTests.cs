using LedgerMatch.Infrastructure.Statements;

namespace LedgerMatch.UnitTests.Statements;

public sealed class AmountParserTests
{
    [Theory]
    [InlineData("1234.56", "1234.56")]
    [InlineData("1234,56", "1234.56")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("1.234.567,89", "1234567.89")]
    [InlineData("1 234,56 €", "1234.56")]
    [InlineData("1234,5", "1234.5")]
    [InlineData("1.234", "1234")]
    [InlineData("1,234", "1234")]
    [InlineData("726", "726")]
    [InlineData("0,01", "0.01")]
    [InlineData("-89,90", "-89.90")]
    [InlineData("+89,90", "89.90")]
    [InlineData("89,90-", "-89.90")]
    [InlineData("(12,00)", "-12.00")]
    [InlineData("EUR 50.00", "50.00")]
    public void Parses_bank_formats(string raw, string expected)
    {
        AmountParser.TryParse(raw, out var amount).Should().BeTrue();

        amount.Should().Be(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("12.3456")]
    [InlineData("1.23.45")]
    [InlineData("1,234.567")]
    [InlineData("1.234,567")]
    [InlineData("1,2,3")]
    [InlineData("0.125")]
    [InlineData("12e3")]
    [InlineData("-")]
    [InlineData(",50")]
    public void Rejects_malformed_amounts(string? raw)
    {
        AmountParser.TryParse(raw, out _).Should().BeFalse();
    }
}

public sealed class DateParserTests
{
    [Theory]
    [InlineData("2026-11-05")]
    [InlineData("05/11/2026")]
    [InlineData("5/11/2026")]
    [InlineData("05-11-2026")]
    [InlineData("05.11.2026")]
    [InlineData("20261105")]
    public void Parses_iso_and_day_first_dates(string raw)
    {
        DateParser.TryParse(raw, out var date).Should().BeTrue();

        date.Should().Be(new DateOnly(2026, 11, 5));
    }

    [Theory]
    [InlineData("11/31/2026")]
    [InlineData("2026/11/05")]
    [InlineData("yesterday")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_ambiguous_or_invalid_dates(string? raw)
    {
        DateParser.TryParse(raw, out _).Should().BeFalse();
    }
}
