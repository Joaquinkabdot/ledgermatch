using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.Domain.Matching;

/// <summary>Allocation of (part of) a bank transaction to an invoice.</summary>
public sealed class Match
{
    // Used by EF Core (constructor binding).
    private Match(
        Guid id,
        Guid bankTransactionId,
        Guid invoiceId,
        decimal amount,
        MatchRule rule,
        decimal confidence,
        MatchStatus status,
        bool confirmedByUser,
        DateTimeOffset createdAt,
        DateTimeOffset? decidedAt)
    {
        Id = id;
        BankTransactionId = bankTransactionId;
        InvoiceId = invoiceId;
        Amount = amount;
        Rule = rule;
        Confidence = confidence;
        Status = status;
        ConfirmedByUser = confirmedByUser;
        CreatedAt = createdAt;
        DecidedAt = decidedAt;
    }

    public Guid Id { get; private set; }
    public Guid BankTransactionId { get; private set; }
    public BankTransaction? BankTransaction { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Invoice? Invoice { get; private set; }
    public decimal Amount { get; private set; }
    public MatchRule Rule { get; private set; }

    /// <summary>Score in [0, 1] assigned by the rule.</summary>
    public decimal Confidence { get; private set; }

    public MatchStatus Status { get; private set; }

    /// <summary>True when a person (not the engine) accepted or rejected the match.</summary>
    public bool ConfirmedByUser { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Optimistic concurrency token (mapped to PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>Creates a match proposed by the engine; accepted matches are applied to the invoice immediately.</summary>
    public static Match Propose(
        BankTransaction transaction,
        Invoice invoice,
        decimal amount,
        MatchRule rule,
        decimal confidence,
        bool autoAccept,
        DateTimeOffset now)
    {
        if (rule == MatchRule.Manual)
        {
            throw new DomainException("Manual matches must be created with Manual().");
        }

        if (confidence is < 0m or > 1m)
        {
            throw new DomainException("Confidence must be between 0 and 1.");
        }

        var match = Create(transaction, invoice, amount, rule, confidence, MatchStatus.Suggested, now);
        if (autoAccept)
        {
            match.Accept(transaction, invoice, byUser: false, now);
        }
        else
        {
            transaction.MarkSuggested();
        }

        return match;
    }

    /// <summary>A match created by a person for a transaction the engine could not reconcile.</summary>
    public static Match Manual(BankTransaction transaction, Invoice invoice, decimal amount, DateTimeOffset now)
    {
        var match = Create(transaction, invoice, amount, MatchRule.Manual, 1m, MatchStatus.Suggested, now);
        match.Accept(transaction, invoice, byUser: true, now);
        return match;
    }

    /// <summary>A user accepts a suggestion. Requires <see cref="BankTransaction"/> and <see cref="Invoice"/> loaded.</summary>
    public void Confirm(DateTimeOffset now)
    {
        EnsurePending();
        Accept(
            BankTransaction ?? throw new InvalidOperationException("BankTransaction must be loaded to confirm a match."),
            Invoice ?? throw new InvalidOperationException("Invoice must be loaded to confirm a match."),
            byUser: true,
            now);
    }

    public void Reject(DateTimeOffset now)
    {
        EnsurePending();
        Status = MatchStatus.Rejected;
        ConfirmedByUser = true;
        DecidedAt = now;
    }

    private static Match Create(
        BankTransaction transaction,
        Invoice invoice,
        decimal amount,
        MatchRule rule,
        decimal confidence,
        MatchStatus status,
        DateTimeOffset now)
    {
        if (!transaction.IsCredit)
        {
            throw new DomainException($"Transaction {transaction.Id} is a debit and cannot be matched to an invoice.");
        }

        if (amount <= 0m)
        {
            throw new DomainException("A match amount must be greater than zero.");
        }

        if (amount > transaction.Amount)
        {
            throw new DomainException("A match cannot allocate more than the transaction amount.");
        }

        return new Match(
            Guid.NewGuid(),
            transaction.Id,
            invoice.Id,
            amount,
            rule,
            decimal.Round(confidence, 3),
            status,
            confirmedByUser: false,
            now,
            decidedAt: null)
        {
            BankTransaction = transaction,
            Invoice = invoice,
        };
    }

    private void Accept(BankTransaction transaction, Invoice invoice, bool byUser, DateTimeOffset now)
    {
        Status = MatchStatus.Accepted;
        ConfirmedByUser = byUser;
        DecidedAt = now;
        invoice.ApplyPayment(Amount);
        transaction.MarkMatched();
    }

    private void EnsurePending()
    {
        if (Status != MatchStatus.Suggested)
        {
            throw new DomainException($"Match {Id} is already {Status}.");
        }
    }
}
