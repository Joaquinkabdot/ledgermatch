using LedgerMatch.Domain.Text;

namespace LedgerMatch.UnitTests.Text;

public sealed class InvoiceReferenceExtractorTests
{
    [Theory]
    [InlineData("FRA 2026/0042", 2026, 42)]
    [InlineData("TRANSF FRA 2026/0040", 2026, 40)]
    [InlineData("pago factura 2026/42", 2026, 42)]
    [InlineData("INV-2026-0042", 2026, 42)]
    [InlineData("F2026/0042", 2026, 42)]
    [InlineData("2026 / 0042 octubre", 2026, 42)]
    [InlineData("REF:2026-000042", 2026, 42)]
    public void Extracts_fully_qualified_references(string text, int year, int sequence)
    {
        InvoiceReferenceExtractor.Extract(text).Should().Equal(new InvoiceReference(year, sequence));
    }

    [Theory]
    [InlineData("INV-42", 42)]
    [InlineData("INV42", 42)]
    [InlineData("Factura nº 42", 42)]
    [InlineData("FACTURA N° 42", 42)]
    [InlineData("fra. 42", 42)]
    [InlineData("FRA:0042", 42)]
    [InlineData("Invoice #42", 42)]
    [InlineData("FACT NUM 42", 42)]
    [InlineData("pago F 42 gracias", 42)]
    public void Extracts_short_references_without_year(string text, int sequence)
    {
        var references = InvoiceReferenceExtractor.Extract(text);

        references.Should().Equal(new InvoiceReference(null, sequence));
        references[0].IsFullyQualified.Should().BeFalse();
    }

    [Fact]
    public void Extracts_several_fully_qualified_references()
    {
        InvoiceReferenceExtractor.Extract("FRAS 2026/0041 Y 2026/0042")
            .Should().Equal(new InvoiceReference(2026, 41), new InvoiceReference(2026, 42));
    }

    [Theory]
    [InlineData("fras. 41, 42 y 43")]
    [InlineData("FACTURAS 41,42,43")]
    [InlineData("INV 41 & 42 AND 43")]
    [InlineData("FRA 41+42+43")]
    public void Extracts_lists_of_short_references(string text)
    {
        InvoiceReferenceExtractor.Extract(text)
            .Select(r => r.Sequence)
            .Should().Equal(41, 42, 43);
    }

    [Fact]
    public void Does_not_read_the_year_of_a_full_reference_as_a_short_one()
    {
        InvoiceReferenceExtractor.Extract("FRA 2026/0042").Should().ContainSingle();
    }

    [Theory]
    [InlineData("DEVOLUCION FIANZA 21/11/2026")]
    [InlineData("PAGO 2026-11-28")]
    [InlineData("PAGO 28-11-2026")]
    [InlineData("IMPORTE 2026.50")]
    [InlineData("PEDIDO 7781")]
    [InlineData("REF 42")]
    [InlineData("TRANSFERENCIA")]
    [InlineData("PAGO FACTURAS OCTUBRE")]
    [InlineData("IBAN ES9121000418450200051332")]
    public void Ignores_dates_amounts_and_unrelated_numbers(string text)
    {
        InvoiceReferenceExtractor.Extract(text).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Returns_nothing_for_empty_text(string? text)
    {
        InvoiceReferenceExtractor.Extract(text).Should().BeEmpty();
    }

    [Fact]
    public void Ignores_sequence_zero_and_duplicates()
    {
        InvoiceReferenceExtractor.Extract("FRA 0, FRA 2026/0042, FACTURA 2026/42")
            .Should().Equal(new InvoiceReference(2026, 42));
    }
}
