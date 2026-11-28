using System.Text;
using LedgerMatch.Domain.Statements;
using LedgerMatch.Infrastructure.Statements;

namespace LedgerMatch.UnitTests.Statements;

public sealed class CsvStatementParserTests
{
    private readonly StatementParser _parser = new();

    [Fact]
    public void Parses_the_repository_sample()
    {
        var content = File.ReadAllBytes(SamplePath("statement-2026-11.csv"));

        var statement = _parser.Parse("statement-2026-11.csv", content);

        statement.Format.Should().Be(StatementFormat.Csv);
        statement.Transactions.Should().HaveCount(10);
        statement.Transactions.Count(t => t.Amount > 0).Should().Be(9);
        statement.Transactions[1].Should().Be(new ParsedTransaction(
            new DateOnly(2026, 11, 5),
            2420.00m,
            "EUR",
            "TALLERES HNOS GARCIA SA",
            "ES60 0049 1500 0512 3456 7892",
            "Factura nº 42",
            "BK2026110500004"));
    }

    [Fact]
    public void Parses_comma_delimited_english_headers_with_quotes()
    {
        const string csv = """"
            booking_date,amount,currency,counterparty_name,counterparty_iban,remittance_info,reference
            2026-11-03,"1,210.00",EUR,"PENA, CONSTRUCCIONES",ES9121000418450200051332,"FRA 2026/0040, gracias",R1
            2026-11-04,-12.5,EUR,BANK,,"commission ""monthly""",R2
            """";

        var transactions = Parse(csv);

        transactions.Should().HaveCount(2);
        transactions[0].Amount.Should().Be(1210.00m);
        transactions[0].CounterpartyName.Should().Be("PENA, CONSTRUCCIONES");
        transactions[0].RemittanceInfo.Should().Be("FRA 2026/0040, gracias");
        transactions[1].Amount.Should().Be(-12.5m);
        transactions[1].CounterpartyIban.Should().BeNull();
        transactions[1].RemittanceInfo.Should().Be("commission \"monthly\"");
    }

    [Fact]
    public void Accepts_tab_delimiters_minimal_columns_and_defaults_currency()
    {
        var transactions = Parse("Fecha\tImporte\n05/11/2026\t100,00\n");

        transactions.Should().ContainSingle().Which.Should().Be(
            new ParsedTransaction(new DateOnly(2026, 11, 5), 100m, "EUR", null, null, null, null));
    }

    [Fact]
    public void Header_matching_ignores_case_accents_and_spacing()
    {
        var transactions = Parse("FECHA OPERACIÓN;IMPORTE;Descripción\n05/11/2026;10,00;Pago\n");

        transactions.Single().RemittanceInfo.Should().Be("Pago");
    }

    [Fact]
    public void Reads_latin1_files_from_older_bank_exports()
    {
        var latin1 = Encoding.Latin1.GetBytes("Fecha;Importe;Ordenante\n05/11/2026;10,00;Peña Martínez\n");

        var statement = _parser.Parse("export.csv", latin1);

        statement.Transactions.Single().CounterpartyName.Should().Be("Peña Martínez");
    }

    [Fact]
    public void Strips_the_utf8_bom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Fecha;Importe\n05/11/2026;10,00\n")).ToArray();

        _parser.Parse("bom.csv", bytes).Transactions.Should().ContainSingle();
    }

    [Fact]
    public void Reports_every_invalid_line_and_imports_nothing()
    {
        const string csv = """
            Fecha;Importe;Divisa
            05/11/2026;10,00;EUR
            31/02/2026;10,00;EUR
            06/11/2026;diez;EUR
            07/11/2026;10,00;USD
            08/11/2026;0,00;EUR
            """;

        var act = () => Parse(csv);

        act.Should().Throw<StatementParseException>()
            .Which.Errors.Should().HaveCount(4)
            .And.Contain(e => e.StartsWith("Line 3:", StringComparison.Ordinal) && e.Contains("booking date"))
            .And.Contain(e => e.StartsWith("Line 4:", StringComparison.Ordinal) && e.Contains("amount"))
            .And.Contain(e => e.StartsWith("Line 5:", StringComparison.Ordinal) && e.Contains("USD"))
            .And.Contain(e => e.StartsWith("Line 6:", StringComparison.Ordinal) && e.Contains("zero"));
    }

    [Theory]
    [InlineData("Concepto;Ordenante\nPago;ACME\n", "Missing required column")]
    [InlineData("Fecha;Importe\n", "no transactions")]
    [InlineData("", "empty")]
    public void Rejects_structurally_invalid_files(string csv, string message)
    {
        var act = () => _parser.Parse("bad.csv", Encoding.UTF8.GetBytes(csv));

        act.Should().Throw<StatementParseException>().Which.Errors.Should().Contain(e => e.Contains(message));
    }

    private IReadOnlyList<ParsedTransaction> Parse(string csv) =>
        _parser.Parse("statement.csv", Encoding.UTF8.GetBytes(csv)).Transactions;

    internal static string SamplePath(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "samples")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new DirectoryNotFoundException("Could not locate the repository 'samples' folder.")
            : Path.Combine(directory.FullName, "samples", fileName);
    }
}

public sealed class Camt053StatementParserTests
{
    private readonly StatementParser _parser = new();

    [Fact]
    public void Parses_the_repository_sample()
    {
        var content = File.ReadAllBytes(CsvStatementParserTests.SamplePath("statement-2026-12.camt053.xml"));

        var statement = _parser.Parse("statement-2026-12.camt053.xml", content);

        statement.Format.Should().Be(StatementFormat.Camt053);
        statement.Transactions.Should().Equal(
            new ParsedTransaction(
                new DateOnly(2026, 12, 1),
                815.00m,
                "EUR",
                "CLINICA DENTAL SONRISA SLP",
                "ES1001822370420201234567",
                "RESTO FRA 2026/0046",
                "BK2026120100003"),
            new ParsedTransaction(
                new DateOnly(2026, 12, 1),
                -45.30m,
                "EUR",
                "TELEFONICA DE ESPANA SAU",
                null,
                "FACTURA MOVILES NOVIEMBRE",
                "BK2026120100004"));
    }

    [Fact]
    public void Detects_xml_by_content_and_supports_newer_schema_versions()
    {
        const string xml = """
            <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08"><BkToCstmrStmt><Stmt>
              <Ntry>
                <Amt Ccy="EUR">10.5</Amt><CdtDbtInd>CRDT</CdtDbtInd>
                <BookgDt><DtTm>2026-11-05T10:15:00+01:00</DtTm></BookgDt>
                <NtryDtls><TxDtls>
                  <Refs><EndToEndId>E2E-1</EndToEndId></Refs>
                  <RltdPties><Dbtr><Pty><Nm>ACME SL</Nm></Pty></Dbtr></RltdPties>
                  <RmtInf><Ustrd>FRA 2026/0001</Ustrd><Ustrd>FRA 2026/0002</Ustrd></RmtInf>
                </TxDtls></NtryDtls>
              </Ntry>
            </Stmt></BkToCstmrStmt></Document>
            """;

        var statement = _parser.Parse("upload.bin", Encoding.UTF8.GetBytes("\n  " + xml));

        statement.Format.Should().Be(StatementFormat.Camt053);
        statement.Transactions.Single().Should().Be(new ParsedTransaction(
            new DateOnly(2026, 11, 5), 10.5m, "EUR", "ACME SL", null, "FRA 2026/0001 FRA 2026/0002", "E2E-1"));
    }

    [Fact]
    public void Falls_back_to_additional_entry_info_without_transaction_details()
    {
        var statement = Parse(Entry("<Amt Ccy=\"EUR\">5.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-11-05</Dt></BookgDt><AddtlNtryInf>TRANSFERENCIA</AddtlNtryInf>"));

        statement.Transactions.Single().RemittanceInfo.Should().Be("TRANSFERENCIA");
    }

    [Theory]
    [InlineData("<Amt Ccy=\"EUR\">abc</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-11-05</Dt></BookgDt>", "Amt")]
    [InlineData("<Amt Ccy=\"EUR\">5.00</Amt><CdtDbtInd>XXXX</CdtDbtInd><BookgDt><Dt>2026-11-05</Dt></BookgDt>", "CdtDbtInd")]
    [InlineData("<Amt Ccy=\"EUR\">5.00</Amt><CdtDbtInd>CRDT</CdtDbtInd>", "BookgDt")]
    [InlineData("<Amt Ccy=\"USD\">5.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-11-05</Dt></BookgDt>", "USD")]
    public void Reports_invalid_entries(string entry, string expected)
    {
        var act = () => Parse(Entry(entry));

        act.Should().Throw<StatementParseException>().Which.Errors.Single().Should().Contain(expected);
    }

    [Fact]
    public void Refuses_dtds_to_prevent_xxe()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE Document [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
            <Document><BkToCstmrStmt><Stmt><Ntry><AddtlNtryInf>&xxe;</AddtlNtryInf></Ntry></Stmt></BkToCstmrStmt></Document>
            """;

        var act = () => _parser.Parse("evil.xml", Encoding.UTF8.GetBytes(xml));

        act.Should().Throw<StatementParseException>().Which.Errors.Single().Should().StartWith("Invalid XML");
    }

    [Theory]
    [InlineData("<Document><Other/></Document>", "not a camt.053")]
    [InlineData("<Document><BkToCstmrStmt><Stmt/></BkToCstmrStmt></Document>", "no entries")]
    [InlineData("<Document><unclosed>", "Invalid XML")]
    public void Rejects_documents_that_are_not_statements(string xml, string expected)
    {
        var act = () => _parser.Parse("file.xml", Encoding.UTF8.GetBytes(xml));

        act.Should().Throw<StatementParseException>().Which.Errors.Single().Should().Contain(expected);
    }

    private ParsedStatement Parse(string xml) => _parser.Parse("statement.xml", Encoding.UTF8.GetBytes(xml));

    private static string Entry(string body) =>
        $"<Document><BkToCstmrStmt><Stmt><Ntry>{body}</Ntry></Stmt></BkToCstmrStmt></Document>";
}

public sealed class StatementParserTests
{
    [Theory]
    [InlineData("statement.xml", "Fecha;Importe", StatementFormat.Camt053)]
    [InlineData("statement.CSV", "<Document/>", StatementFormat.Camt053)]
    [InlineData("statement.csv", "Fecha;Importe", StatementFormat.Csv)]
    [InlineData("statement.txt", "  \r\n<Document/>", StatementFormat.Camt053)]
    public void Detects_format_by_extension_or_content(string fileName, string content, StatementFormat expected)
    {
        StatementParser.DetectFormat(fileName, Encoding.UTF8.GetBytes(content)).Should().Be(expected);
    }

    [Fact]
    public void Rejects_empty_uploads()
    {
        var act = () => new StatementParser().Parse("empty.csv", ReadOnlyMemory<byte>.Empty);

        act.Should().Throw<StatementParseException>();
    }
}
