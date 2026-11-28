using LedgerMatch.Domain.Text;

namespace LedgerMatch.UnitTests.Text;

public sealed class NameNormalizerTests
{
    [Theory]
    [InlineData("Construcciones Peña, S.L.", "CONSTRUCCIONES PENA")]
    [InlineData("CONSTRUCCIONES PENA SL", "CONSTRUCCIONES PENA")]
    [InlineData("Construcciones Peña S. L.", "CONSTRUCCIONES PENA")]
    [InlineData("Talleres Hermanos García, S.A.", "TALLERES HERMANOS GARCIA")]
    [InlineData("Clínica Dental Sonrisa S.L.P.", "CLINICA DENTAL SONRISA")]
    [InlineData("Logística Ñandú Sociedad Limitada", "LOGISTICA NANDU")]
    [InlineData("Acme Holdings Ltd", "ACME HOLDINGS")]
    [InlineData("Müller GmbH", "MULLER")]
    [InlineData("  juan   pérez-lópez  ", "JUAN PEREZ LOPEZ")]
    public void Normalizes_names_for_comparison(string input, string expected)
    {
        NameNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Keeps_a_name_that_is_only_a_legal_suffix()
    {
        NameNormalizer.Normalize("S.A.").Should().Be("SA");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Returns_empty_for_blank_names(string? input)
    {
        NameNormalizer.Normalize(input).Should().BeEmpty();
    }
}

public sealed class IbanNormalizerTests
{
    [Theory]
    [InlineData("ES91 2100 0418 4502 0005 1332", "ES9121000418450200051332")]
    [InlineData("es91-2100-0418-4502-0005-1332", "ES9121000418450200051332")]
    public void Normalizes_to_electronic_format(string input, string expected)
    {
        IbanNormalizer.Normalize(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("ES91 2100 0418 4502 0005 1332")]
    [InlineData("ES6000491500051234567892")]
    [InlineData("DE89 3704 0044 0532 0130 00")]
    [InlineData("GB82 WEST 1234 5698 7654 32")]
    public void Accepts_valid_ibans(string iban)
    {
        IbanNormalizer.IsValid(iban).Should().BeTrue();
    }

    [Theory]
    [InlineData("ES92 2100 0418 4502 0005 1332")] // wrong check digits
    [InlineData("ES91 2100 0418 4502 0005 1333")] // typo in the account
    [InlineData("ES91")]
    [InlineData("1234567890123456")]
    [InlineData("ES91 2100 0418 4502 0005 133!")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_invalid_ibans(string? iban)
    {
        IbanNormalizer.IsValid(iban).Should().BeFalse();
    }
}
