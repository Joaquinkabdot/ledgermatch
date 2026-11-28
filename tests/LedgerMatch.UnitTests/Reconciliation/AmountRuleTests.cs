using LedgerMatch.Domain.Reconciliation;
using LedgerMatch.Domain.Reconciliation.Rules;
using static LedgerMatch.UnitTests.TestData;

namespace LedgerMatch.UnitTests.Reconciliation;

public sealed class ExactAmountSameCustomerRuleTests
{
    private readonly ExactAmountSameCustomerRule _rule = new();

    [Fact]
    public void Matches_by_iban_and_exact_amount()
    {
        var invoice = Invoice("2026/0048", 999.99m, Pena);

        var match = _rule.TryMatch(Payment(999.99m, iban: "ES91 2100 0418 4502 0005 1332"), Context([invoice]));

        match!.Confidence.Should().Be(ExactAmountSameCustomerRule.ByIban);
        match.Allocations.Should().Equal(new Allocation(invoice.Id, 999.99m));
    }

    [Fact]
    public void Matches_by_normalized_name_when_iban_is_unknown()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);

        var match = _rule.TryMatch(Payment(726m, name: "DISTRIBUCIONES LEVANTE, S.L."), Context([invoice]));

        match!.Confidence.Should().Be(ExactAmountSameCustomerRule.ByName);
    }

    [Fact]
    public void Several_candidates_produce_a_suggestion_for_the_oldest()
    {
        var older = Invoice("2026/0010", 500m, Pena, due: new DateOnly(2026, 10, 15));
        var newer = Invoice("2026/0020", 500m, Pena, due: new DateOnly(2026, 10, 30));

        var match = _rule.TryMatch(Payment(500m, iban: PenaIban), Context([newer, older]));

        match!.Confidence.Should().Be(ExactAmountSameCustomerRule.Ambiguous);
        match.Allocations.Single().InvoiceId.Should().Be(older.Id);
    }

    [Fact]
    public void Ignores_other_customers_and_other_amounts()
    {
        var invoices = new[] { Invoice("2026/0001", 500m, Garcia), Invoice("2026/0002", 499.99m, Pena) };

        _rule.TryMatch(Payment(500m, iban: PenaIban), Context(invoices)).Should().BeNull();
    }

    [Fact]
    public void Unknown_payer_does_not_match()
    {
        _rule.TryMatch(Payment(500m, name: "NOBODY"), Context([Invoice("2026/0001", 500m)])).Should().BeNull();
    }

    [Theory]
    [InlineData(2026, 9, 30)] // before the invoice was issued
    [InlineData(2027, 1, 1)] // more than 60 days after the due date
    public void Ignores_payments_outside_the_window(int year, int month, int day)
    {
        var invoice = Invoice("2026/0001", 500m, Pena, issued: new DateOnly(2026, 10, 1), due: new DateOnly(2026, 10, 31));

        _rule.TryMatch(Payment(500m, iban: PenaIban, booked: new DateOnly(year, month, day)), Context([invoice]))
            .Should().BeNull();
    }

    [Fact]
    public void Window_edges_are_inclusive_and_configurable()
    {
        var invoice = Invoice("2026/0001", 500m, Pena, issued: new DateOnly(2026, 10, 1), due: new DateOnly(2026, 10, 31));
        var options = new ReconciliationOptions { PaymentWindowDaysAfterDue = 10 };

        _rule.TryMatch(Payment(500m, iban: PenaIban, booked: new DateOnly(2026, 11, 10)), Context([invoice], options)).Should().NotBeNull();
        _rule.TryMatch(Payment(500m, iban: PenaIban, booked: new DateOnly(2026, 11, 11)), Context([invoice], options)).Should().BeNull();
    }
}

public sealed class SubsetSumRuleTests
{
    private readonly SubsetSumRule _rule = new();

    [Fact]
    public void One_transfer_paying_two_invoices_is_split_by_balance()
    {
        var first = Invoice("2026/0043", 363m, Garcia, due: new DateOnly(2026, 11, 19));
        var second = Invoice("2026/0044", 484m, Garcia, due: new DateOnly(2026, 11, 24));
        var unrelated = Invoice("2026/0050", 100m, Garcia);

        var match = _rule.TryMatch(Payment(847m, "PAGO FACTURAS OCTUBRE", iban: GarciaIban), Context([unrelated, second, first]));

        match!.Confidence.Should().Be(SubsetSumRule.UniqueByIban);
        match.Allocations.Should().BeEquivalentTo([new Allocation(first.Id, 363m), new Allocation(second.Id, 484m)]);
    }

    [Fact]
    public void Identification_by_name_scores_lower()
    {
        var invoices = new[] { Invoice("2026/0001", 100m, Levante), Invoice("2026/0002", 200m, Levante) };

        var match = _rule.TryMatch(Payment(300m, name: "Distribuciones Levante"), Context(invoices));

        match!.Confidence.Should().Be(SubsetSumRule.UniqueByName);
    }

    [Fact]
    public void Several_combinations_make_it_a_suggestion()
    {
        var invoices = new[]
        {
            Invoice("2026/0001", 100m, Pena),
            Invoice("2026/0002", 200m, Pena),
            Invoice("2026/0003", 150m, Pena),
            Invoice("2026/0004", 150m, Pena),
        };

        var match = _rule.TryMatch(Payment(300m, iban: PenaIban), Context(invoices));

        match!.Confidence.Should().Be(SubsetSumRule.Ambiguous);
    }

    [Fact]
    public void Only_the_oldest_candidates_are_searched()
    {
        var invoices = Enumerable.Range(1, 5)
            .Select(i => Invoice($"2026/{i:D4}", i * 10m, Pena, due: new DateOnly(2026, 10, i)))
            .ToList();
        var options = new ReconciliationOptions { MaxSubsetCandidates = 3 };

        // 40 + 50 needs the 4th and 5th oldest invoices, which are beyond the bound.
        _rule.TryMatch(Payment(90m, iban: PenaIban, booked: new DateOnly(2026, 10, 20)), Context(invoices, options)).Should().BeNull();
        _rule.TryMatch(Payment(50m, iban: PenaIban, booked: new DateOnly(2026, 10, 20)), Context(invoices, options)).Should().NotBeNull();
    }

    [Fact]
    public void Needs_at_least_two_invoices_and_a_known_payer()
    {
        _rule.TryMatch(Payment(100m, iban: PenaIban), Context([Invoice("2026/0001", 100m)])).Should().BeNull();
        _rule.TryMatch(
                Payment(300m, name: "NOBODY"),
                Context([Invoice("2026/0001", 100m), Invoice("2026/0002", 200m)]))
            .Should().BeNull();
    }
}

public sealed class FuzzyNameRuleTests
{
    private readonly FuzzyNameRule _rule = new();

    [Fact]
    public void Similar_name_with_exact_amount_is_a_suggestion()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);

        var match = _rule.TryMatch(Payment(726m, name: "DISTRIB. LEVANTE"), Context([invoice]));

        match.Should().NotBeNull();
        match!.Allocations.Should().Equal(new Allocation(invoice.Id, 726m));
        match.Confidence.Should().BeLessThan(new ReconciliationOptions().AutoAcceptThreshold);
        match.Confidence.Should().BeGreaterThan(0.6m);
    }

    [Fact]
    public void Picks_the_most_similar_customer()
    {
        var pena = Invoice("2026/0001", 100m, Pena);
        var garcia = Invoice("2026/0002", 100m, Garcia);

        var match = _rule.TryMatch(Payment(100m, name: "TALLERES HNOS GARCIA"), Context([pena, garcia]));

        match!.Allocations.Single().InvoiceId.Should().Be(garcia.Id);
    }

    [Fact]
    public void Confidence_is_scaled_similarity()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);

        var match = _rule.TryMatch(Payment(726m, name: "LEVANTE DISTRIBUCIONES"), Context([invoice]));

        match!.Confidence.Should().Be(FuzzyNameRule.ConfidenceFactor);
    }

    [Fact]
    public void Dissimilar_names_or_different_amounts_do_not_match()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);

        _rule.TryMatch(Payment(726m, name: "JUAN PEREZ LOPEZ"), Context([invoice])).Should().BeNull();
        _rule.TryMatch(Payment(725m, name: "DISTRIB. LEVANTE"), Context([invoice])).Should().BeNull();
        _rule.TryMatch(Payment(726m), Context([invoice])).Should().BeNull();
    }

    [Fact]
    public void Threshold_is_configurable()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);
        var strict = new ReconciliationOptions { MinNameSimilarity = 0.99m };

        _rule.TryMatch(Payment(726m, name: "DISTRIB. LEVANTE"), Context([invoice], strict)).Should().BeNull();
    }
}
