using LedgerMatch.Domain.Reconciliation;
using LedgerMatch.Domain.Reconciliation.Rules;
using static LedgerMatch.UnitTests.TestData;

namespace LedgerMatch.UnitTests.Reconciliation;

public sealed class InvoiceReferenceRuleTests
{
    private readonly InvoiceReferenceRule _rule = new();

    [Fact]
    public void Full_reference_with_exact_amount_is_certain()
    {
        var invoice = Invoice("2026/0040", 1210m);
        var payment = Payment(1210m, "TRANSF FRA 2026/0040");

        var match = _rule.TryMatch(payment, Context([invoice]));

        match.Should().NotBeNull();
        match!.Confidence.Should().Be(InvoiceReferenceRule.QualifiedExactAmount);
        match.Allocations.Should().Equal(new Allocation(invoice.Id, 1210m));
    }

    [Fact]
    public void Partial_payment_against_a_full_reference_is_allocated_in_full_to_that_invoice()
    {
        var invoice = Invoice("2026/0046", 1815m);

        var match = _rule.TryMatch(Payment(1000m, "A CUENTA FRA 2026/0046"), Context([invoice]));

        match!.Confidence.Should().Be(InvoiceReferenceRule.QualifiedAmountMismatch);
        match.Allocations.Should().Equal(new Allocation(invoice.Id, 1000m));
    }

    [Fact]
    public void Overpayment_is_allocated_entirely_so_the_invoice_shows_as_overpaid()
    {
        var invoice = Invoice("2026/0041", 605m);

        var match = _rule.TryMatch(Payment(650m, "FRA 2026/0041"), Context([invoice]));

        match!.Allocations.Should().Equal(new Allocation(invoice.Id, 650m));
    }

    [Fact]
    public void Short_reference_paid_by_the_invoice_owner_counts_as_qualified()
    {
        var invoice = Invoice("2026/0042", 2420m, Garcia);
        var payment = Payment(2420m, "Factura nº 42", iban: "ES60 0049 1500 0512 3456 7892");

        var match = _rule.TryMatch(payment, Context([invoice]));

        match!.Confidence.Should().Be(InvoiceReferenceRule.QualifiedExactAmount);
    }

    [Fact]
    public void Short_reference_from_an_unknown_payer_is_weaker()
    {
        var invoice = Invoice("2026/0042", 2420m, Garcia);

        var exact = _rule.TryMatch(Payment(2420m, "INV-42", name: "SOMEONE ELSE"), Context([invoice]));
        var mismatch = _rule.TryMatch(Payment(2000m, "INV-42", name: "SOMEONE ELSE"), Context([invoice]));

        exact!.Confidence.Should().Be(InvoiceReferenceRule.UnqualifiedExactAmount);
        mismatch!.Confidence.Should().Be(InvoiceReferenceRule.UnqualifiedAmountMismatch);
    }

    [Fact]
    public void Ambiguous_short_reference_is_resolved_by_the_payer()
    {
        var lastYear = Invoice("2025/0042", 300m, Pena, issued: new DateOnly(2025, 3, 1));
        var thisYear = Invoice("2026/0042", 300m, Garcia);

        var match = _rule.TryMatch(Payment(300m, "INV-42", iban: GarciaIban), Context([lastYear, thisYear]));

        match!.Allocations.Should().ContainSingle().Which.InvoiceId.Should().Be(thisYear.Id);
    }

    [Fact]
    public void Ambiguous_short_reference_without_a_known_payer_does_not_match()
    {
        var invoices = new[] { Invoice("2025/0042", 300m, Pena), Invoice("2026/0042", 300m, Garcia) };

        _rule.TryMatch(Payment(300m, "INV-42"), Context(invoices)).Should().BeNull();
    }

    [Fact]
    public void Several_references_spread_the_amount_oldest_due_first()
    {
        var older = Invoice("2026/0043", 363m, Garcia, due: new DateOnly(2026, 11, 19));
        var newer = Invoice("2026/0044", 484m, Garcia, due: new DateOnly(2026, 11, 24));

        var match = _rule.TryMatch(Payment(847m, "FRAS 2026/0044 Y 2026/0043"), Context([newer, older]));

        match!.Confidence.Should().Be(InvoiceReferenceRule.QualifiedExactAmount);
        match.Allocations.Should().Equal(new Allocation(older.Id, 363m), new Allocation(newer.Id, 484m));
    }

    [Fact]
    public void Short_payment_for_several_references_fills_the_oldest_first()
    {
        var older = Invoice("2026/0043", 363m, due: new DateOnly(2026, 11, 19));
        var newer = Invoice("2026/0044", 484m, due: new DateOnly(2026, 11, 24));

        var match = _rule.TryMatch(Payment(400m, "FRA 2026/0043, FRA 2026/0044"), Context([older, newer]));

        match!.Confidence.Should().Be(InvoiceReferenceRule.QualifiedAmountMismatch);
        match.Allocations.Should().Equal(new Allocation(older.Id, 363m), new Allocation(newer.Id, 37m));
    }

    [Fact]
    public void Reference_to_an_unknown_or_settled_invoice_does_not_match()
    {
        var paid = Invoice("2026/0040", 0m);

        _rule.TryMatch(Payment(100m, "FRA 2026/0040"), Context([paid])).Should().BeNull();
        _rule.TryMatch(Payment(100m, "FRA 2026/0999"), Context([paid])).Should().BeNull();
    }

    [Fact]
    public void Rejected_pairs_are_not_proposed_again()
    {
        var invoice = Invoice("2026/0040", 1210m);
        var payment = Payment(1210m, "FRA 2026/0040");
        var rejected = new HashSet<MatchKey> { new(payment.Id, invoice.Id) };

        _rule.TryMatch(payment, Context([invoice], rejected: rejected)).Should().BeNull();
    }

    [Fact]
    public void Payment_without_reference_does_not_match()
    {
        _rule.TryMatch(Payment(1210m, "TRANSFERENCIA"), Context([Invoice("2026/0040", 1210m)])).Should().BeNull();
    }
}
