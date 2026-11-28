using LedgerMatch.Domain.Text;

namespace LedgerMatch.UnitTests.Text;

public sealed class StringSimilarityTests
{
    // Reference values from Winkler (1990) and the Jaro-Winkler literature.
    [Theory]
    [InlineData("MARTHA", "MARHTA", 0.961)]
    [InlineData("DWAYNE", "DUANE", 0.840)]
    [InlineData("DIXON", "DICKSONX", 0.813)]
    public void Jaro_winkler_matches_reference_values(string left, string right, double expected)
    {
        StringSimilarity.JaroWinkler(left, right).Should().BeApproximately(expected, 0.001);
    }

    [Fact]
    public void Identical_strings_score_one_and_disjoint_strings_zero()
    {
        StringSimilarity.JaroWinkler("LEVANTE", "LEVANTE").Should().Be(1);
        StringSimilarity.JaroWinkler("ABC", "XYZ").Should().Be(0);
        StringSimilarity.Jaro(string.Empty, string.Empty).Should().Be(1);
        StringSimilarity.Jaro("A", string.Empty).Should().Be(0);
    }

    [Fact]
    public void Name_similarity_ignores_word_order()
    {
        StringSimilarity.NameSimilarity("PENA CONSTRUCCIONES", "CONSTRUCCIONES PENA").Should().Be(1m);
    }

    [Fact]
    public void Truncated_bank_names_stay_very_similar()
    {
        StringSimilarity.NameSimilarity("PANADERIA ARTESANA MARTIN", "PANADERIA ARTESANA MARTINEZ")
            .Should().BeGreaterThan(0.95m);
    }

    [Fact]
    public void Different_companies_score_low()
    {
        StringSimilarity.NameSimilarity("JUAN PEREZ LOPEZ", "DISTRIBUCIONES LEVANTE").Should().BeLessThan(0.7m);
    }

    [Fact]
    public void Empty_names_never_match()
    {
        StringSimilarity.NameSimilarity(string.Empty, "LEVANTE").Should().Be(0m);
    }
}
