using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Customers;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.UnitTests.Domain;

public sealed class InvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_invoice_is_open_and_fully_outstanding()
    {
        var invoice = NewInvoice(100m);

        invoice.Status.Should().Be(InvoiceStatus.Open);
        invoice.Outstanding.Should().Be(100m);
        invoice.Currency.Should().Be(Currency.Euro);
        invoice.Number.Should().Be("2026/0042");
    }

    [Theory]
    [InlineData(new[] { 40.00 }, InvoiceStatus.PartiallyPaid, 60.00)]
    [InlineData(new[] { 40.00, 60.00 }, InvoiceStatus.Paid, 0.00)]
    [InlineData(new[] { 100.00, 0.01 }, InvoiceStatus.Overpaid, 0.00)]
    public void Status_follows_the_paid_amount(double[] payments, InvoiceStatus expected, double outstanding)
    {
        var invoice = NewInvoice(100m);

        foreach (var payment in payments)
        {
            invoice.ApplyPayment((decimal)payment);
        }

        invoice.Status.Should().Be(expected);
        invoice.Outstanding.Should().Be((decimal)outstanding);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.001)]
    public void Rejects_invalid_amounts(double amount)
    {
        var act = () => NewInvoice((decimal)amount);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Due_date_cannot_precede_issue_date()
    {
        var act = () => Invoice.Issue(
            InvoiceNumber.Parse("2026/0001"), Guid.NewGuid(), new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1), 10m, Now);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Rejects_non_positive_payments()
    {
        var act = () => NewInvoice(100m).ApplyPayment(0m);

        act.Should().Throw<DomainException>();
    }

    internal static Invoice NewInvoice(decimal amount) =>
        Invoice.Issue(InvoiceNumber.Parse("2026/42"), Guid.NewGuid(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), amount, Now);
}

public sealed class InvoiceNumberTests
{
    [Theory]
    [InlineData("2026/0042", 2026, 42, "2026/0042")]
    [InlineData("2026/42", 2026, 42, "2026/0042")]
    [InlineData(" 2026/123456 ", 2026, 123456, "2026/123456")]
    public void Parses_and_canonicalizes(string input, int year, int sequence, string canonical)
    {
        InvoiceNumber.TryParse(input, out var number).Should().BeTrue();

        number.Should().Be(new InvoiceNumber(year, sequence));
        number.ToString().Should().Be(canonical);
    }

    [Theory]
    [InlineData("2026-0042")]
    [InlineData("INV-42")]
    [InlineData("1999/0001")]
    [InlineData("2026/0000")]
    [InlineData("2026/1234567")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_other_formats(string? input)
    {
        InvoiceNumber.TryParse(input, out _).Should().BeFalse();
    }

    [Fact]
    public void Parse_throws_on_invalid_input()
    {
        var act = () => InvoiceNumber.Parse("nope");

        act.Should().Throw<FormatException>();
    }
}

public sealed class CustomerTests
{
    [Fact]
    public void Stores_normalized_name_and_iban()
    {
        var customer = Customer.Create("  Construcciones Peña, S.L. ", "es91 2100 0418 4502 0005 1332", DateTimeOffset.UnixEpoch);

        customer.Name.Should().Be("Construcciones Peña, S.L.");
        customer.NormalizedName.Should().Be("CONSTRUCCIONES PENA");
        customer.Iban.Should().Be("ES9121000418450200051332");
    }

    [Fact]
    public void Update_recomputes_normalized_fields()
    {
        var customer = Customer.Create("Old Name SL", null, DateTimeOffset.UnixEpoch);

        customer.Update("Nuevo Nombre S.A.", " ");

        customer.NormalizedName.Should().Be("NUEVO NOMBRE");
        customer.Iban.Should().BeNull();
    }
}

public sealed class MatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Auto_accepted_proposal_pays_the_invoice_and_matches_the_transaction()
    {
        var (transaction, invoice) = Pair(100m, 100m);

        var match = Match.Propose(transaction, invoice, 100m, MatchRule.InvoiceReference, 1m, autoAccept: true, Now);

        match.Status.Should().Be(MatchStatus.Accepted);
        match.ConfirmedByUser.Should().BeFalse();
        invoice.Status.Should().Be(InvoiceStatus.Paid);
        transaction.Status.Should().Be(TransactionStatus.Matched);
    }

    [Fact]
    public void Suggestion_changes_nothing_until_confirmed()
    {
        var (transaction, invoice) = Pair(100m, 100m);

        var match = Match.Propose(transaction, invoice, 100m, MatchRule.FuzzyName, 0.7m, autoAccept: false, Now);

        match.Status.Should().Be(MatchStatus.Suggested);
        invoice.PaidAmount.Should().Be(0m);
        transaction.Status.Should().Be(TransactionStatus.Suggested);

        match.Confirm(Now);

        match.Status.Should().Be(MatchStatus.Accepted);
        match.ConfirmedByUser.Should().BeTrue();
        match.DecidedAt.Should().Be(Now);
        invoice.Status.Should().Be(InvoiceStatus.Paid);
        transaction.Status.Should().Be(TransactionStatus.Matched);
    }

    [Fact]
    public void Rejected_suggestion_leaves_the_invoice_untouched()
    {
        var (transaction, invoice) = Pair(100m, 100m);
        var match = Match.Propose(transaction, invoice, 100m, MatchRule.FuzzyName, 0.7m, autoAccept: false, Now);

        match.Reject(Now);
        transaction.Reevaluate(hasAcceptedMatches: false, hasPendingSuggestions: false);

        match.Status.Should().Be(MatchStatus.Rejected);
        invoice.Status.Should().Be(InvoiceStatus.Open);
        transaction.Status.Should().Be(TransactionStatus.Unmatched);
    }

    [Fact]
    public void Decisions_are_final()
    {
        var (transaction, invoice) = Pair(100m, 100m);
        var match = Match.Propose(transaction, invoice, 100m, MatchRule.FuzzyName, 0.7m, autoAccept: false, Now);
        match.Reject(Now);

        var confirm = () => match.Confirm(Now);
        var rejectAgain = () => match.Reject(Now);

        confirm.Should().Throw<DomainException>();
        rejectAgain.Should().Throw<DomainException>();
    }

    [Fact]
    public void Manual_match_is_accepted_and_flagged_as_user_decision()
    {
        var (transaction, invoice) = Pair(150m, 100m);

        var match = Match.Manual(transaction, invoice, 100m, Now);

        match.Rule.Should().Be(MatchRule.Manual);
        match.Status.Should().Be(MatchStatus.Accepted);
        match.ConfirmedByUser.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceStatus.Paid);
    }

    [Fact]
    public void Guards_against_invalid_matches()
    {
        var (transaction, invoice) = Pair(100m, 100m);
        var (debit, _) = Pair(-100m, 100m);

        FluentActions.Invoking(() => Match.Propose(transaction, invoice, 101m, MatchRule.InvoiceReference, 1m, true, Now))
            .Should().Throw<DomainException>().WithMessage("*more than the transaction*");
        FluentActions.Invoking(() => Match.Propose(transaction, invoice, 0m, MatchRule.InvoiceReference, 1m, true, Now))
            .Should().Throw<DomainException>();
        FluentActions.Invoking(() => Match.Propose(transaction, invoice, 10m, MatchRule.InvoiceReference, 1.5m, true, Now))
            .Should().Throw<DomainException>();
        FluentActions.Invoking(() => Match.Propose(transaction, invoice, 10m, MatchRule.Manual, 1m, true, Now))
            .Should().Throw<DomainException>();
        FluentActions.Invoking(() => Match.Manual(debit, invoice, 10m, Now))
            .Should().Throw<DomainException>().WithMessage("*debit*");
    }

    private static (BankTransaction Transaction, Invoice Invoice) Pair(decimal paid, decimal invoiced)
    {
        var statement = BankStatement.Import(
            "statement.csv",
            new string('a', 64),
            StatementFormat.Csv,
            [new ParsedTransaction(new DateOnly(2026, 11, 5), paid, "EUR", "PAYER", null, null, null)],
            Now);

        return (statement.Transactions[0], InvoiceTests.NewInvoice(invoiced));
    }
}

public sealed class BankStatementTests
{
    [Fact]
    public void Import_normalizes_lines_and_ignores_debits()
    {
        var statement = BankStatement.Import(
            "nov.csv",
            new string('b', 64),
            StatementFormat.Csv,
            [
                new ParsedTransaction(new DateOnly(2026, 11, 5), 100m, "eur", " ACME ", "es91 2100 0418 4502 0005 1332", " FRA 1 ", null),
                new ParsedTransaction(new DateOnly(2026, 11, 6), -20m, "EUR", "SUPPLIER", null, null, null),
            ],
            DateTimeOffset.UnixEpoch);

        statement.Transactions.Should().HaveCount(2);
        var credit = statement.Transactions[0];
        credit.Status.Should().Be(TransactionStatus.Unmatched);
        credit.CounterpartyName.Should().Be("ACME");
        credit.CounterpartyIban.Should().Be("ES9121000418450200051332");
        credit.RemittanceInfo.Should().Be("FRA 1");
        credit.BankStatementId.Should().Be(statement.Id);
        statement.Transactions[1].Status.Should().Be(TransactionStatus.Ignored);
    }

    [Fact]
    public void Rejects_foreign_currencies()
    {
        var act = () => BankStatement.Import(
            "usd.csv",
            new string('c', 64),
            StatementFormat.Csv,
            [new ParsedTransaction(new DateOnly(2026, 11, 5), 100m, "USD", null, null, null, null)],
            DateTimeOffset.UnixEpoch);

        act.Should().Throw<DomainException>().WithMessage("*EUR*");
    }

    [Fact]
    public void Reevaluate_prefers_accepted_then_pending()
    {
        var transaction = BankStatement.Import(
            "x.csv",
            new string('d', 64),
            StatementFormat.Csv,
            [new ParsedTransaction(new DateOnly(2026, 11, 5), 100m, "EUR", null, null, null, null)],
            DateTimeOffset.UnixEpoch).Transactions[0];

        transaction.Reevaluate(hasAcceptedMatches: false, hasPendingSuggestions: true);
        transaction.Status.Should().Be(TransactionStatus.Suggested);

        transaction.Reevaluate(hasAcceptedMatches: true, hasPendingSuggestions: true);
        transaction.Status.Should().Be(TransactionStatus.Matched);

        var suggestAfterMatch = transaction.MarkSuggested;
        suggestAfterMatch.Should().Throw<DomainException>();
    }
}
