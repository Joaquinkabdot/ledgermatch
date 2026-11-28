using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Reconciliation;
using static LedgerMatch.UnitTests.TestData;

namespace LedgerMatch.UnitTests.Reconciliation;

public sealed class ReconciliationEngineTests
{
    private static readonly ReconciliationOptions Options = new();
    private readonly ReconciliationEngine _engine = new(Options);

    [Fact]
    public void Default_rules_are_ordered_by_strength_of_evidence()
    {
        ReconciliationEngine.DefaultRules.Select(r => r.Rule).Should().Equal(
            MatchRule.InvoiceReference,
            MatchRule.ExactAmountSameCustomer,
            MatchRule.MultiInvoiceSubsetSum,
            MatchRule.FuzzyName);
    }

    [Fact]
    public void First_matching_rule_wins()
    {
        // Both rule 1 (reference) and rule 2 (IBAN + amount) apply; the reference must win.
        var invoice = Invoice("2026/0040", 1210m, Pena);
        var payment = Payment(1210m, "FRA 2026/0040", iban: PenaIban);

        var result = _engine.Reconcile([payment], [invoice], new HashSet<MatchKey>());

        result.Proposals.Should().ContainSingle().Which.Rule.Should().Be(MatchRule.InvoiceReference);
    }

    [Fact]
    public void Proposals_at_or_above_the_threshold_are_auto_accepted()
    {
        var invoices = new[] { Invoice("2026/0045", 726m, Levante), Invoice("2026/0040", 1210m, Pena) };
        var payments = new[]
        {
            Payment(1210m, "FRA 2026/0040"),
            Payment(726m, name: "DISTRIB. LEVANTE"),
        };

        var result = _engine.Reconcile(payments, invoices, new HashSet<MatchKey>());

        result.Proposals.Should().HaveCount(2);
        result.Proposals.Single(p => p.Rule == MatchRule.InvoiceReference).AutoAccept.Should().BeTrue();
        result.Proposals.Single(p => p.Rule == MatchRule.FuzzyName).AutoAccept.Should().BeFalse();
    }

    [Fact]
    public void An_invoice_settled_earlier_in_the_run_is_not_matched_again()
    {
        var invoice = Invoice("2026/0040", 500m, Pena);
        var first = Payment(500m, "FRA 2026/0040", booked: new DateOnly(2026, 11, 3));
        var duplicate = Payment(500m, iban: PenaIban, booked: new DateOnly(2026, 11, 4));

        var result = _engine.Reconcile([duplicate, first], [invoice], new HashSet<MatchKey>());

        result.Proposals.Should().ContainSingle().Which.TransactionId.Should().Be(first.Id);
        result.UnmatchedTransactionIds.Should().Equal(duplicate.Id);
    }

    [Fact]
    public void Suggestions_do_not_consume_the_invoice_balance()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);
        var fuzzy = Payment(726m, name: "DISTRIB. LEVANTE", booked: new DateOnly(2026, 11, 3));
        var exact = Payment(726m, name: "Distribuciones Levante S.L.", booked: new DateOnly(2026, 11, 4));

        var result = _engine.Reconcile([fuzzy, exact], [invoice], new HashSet<MatchKey>());

        result.Proposals.Should().HaveCount(2);
        result.Proposals.Last().AutoAccept.Should().BeTrue();
    }

    [Fact]
    public void Rejected_pairs_fall_through_to_the_next_rule_or_stay_unmatched()
    {
        var invoice = Invoice("2026/0040", 1210m, Pena);
        var payment = Payment(1210m, "FRA 2026/0040", iban: PenaIban);
        var rejected = new HashSet<MatchKey> { new(payment.Id, invoice.Id) };

        var result = _engine.Reconcile([payment], [invoice], rejected);

        result.Proposals.Should().BeEmpty();
        result.UnmatchedTransactionIds.Should().Equal(payment.Id);
    }

    [Fact]
    public void Debits_are_ignored()
    {
        var result = _engine.Reconcile([Payment(-89.90m, "RECIBO LUZ")], [Invoice("2026/0001", 89.90m)], new HashSet<MatchKey>());

        result.Proposals.Should().BeEmpty();
        result.UnmatchedTransactionIds.Should().BeEmpty();
    }

    [Fact]
    public void Threshold_comes_from_options()
    {
        var invoice = Invoice("2026/0045", 726m, Levante);
        var lenient = new ReconciliationEngine(new ReconciliationOptions { AutoAcceptThreshold = 0.5m });

        var result = lenient.Reconcile([Payment(726m, name: "DISTRIB. LEVANTE")], [invoice], new HashSet<MatchKey>());

        result.Proposals.Single().AutoAccept.Should().BeTrue();
    }

    [Fact]
    public void Reconciles_the_sample_statement_scenario()
    {
        var invoices = new[]
        {
            Invoice("2026/0040", 1210m, Pena),
            Invoice("2026/0042", 2420m, Garcia),
            Invoice("2026/0043", 363m, Garcia),
            Invoice("2026/0044", 484m, Garcia),
            Invoice("2026/0045", 726m, Levante),
            Invoice("2026/0046", 1815m, Pena),
        };
        var payments = new[]
        {
            Payment(1210m, "TRANSF FRA 2026/0040", iban: PenaIban, booked: new DateOnly(2026, 11, 3)),
            Payment(2420m, "Factura nº 42", iban: GarciaIban, booked: new DateOnly(2026, 11, 5)),
            Payment(726m, "PAGO PEDIDO 7781", name: "DISTRIBUCIONES LEVANTE, S.L.", booked: new DateOnly(2026, 11, 8)),
            Payment(847m, "PAGO FACTURAS OCTUBRE", iban: GarciaIban, booked: new DateOnly(2026, 11, 12)),
            Payment(1000m, "A CUENTA FRA 2026/0046", booked: new DateOnly(2026, 11, 14)),
            Payment(150m, "DEVOLUCION FIANZA 21/11/2026", name: "JUAN PEREZ LOPEZ", booked: new DateOnly(2026, 11, 21)),
        };

        var result = _engine.Reconcile(payments, invoices, new HashSet<MatchKey>());

        result.Proposals.Select(p => p.Rule).Should().Equal(
            MatchRule.InvoiceReference,
            MatchRule.InvoiceReference,
            MatchRule.ExactAmountSameCustomer,
            MatchRule.MultiInvoiceSubsetSum,
            MatchRule.InvoiceReference);
        result.Proposals.Should().OnlyContain(p => p.AutoAccept);
        result.UnmatchedTransactionIds.Should().Equal(payments[^1].Id);
    }
}
