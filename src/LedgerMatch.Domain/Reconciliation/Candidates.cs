using LedgerMatch.Domain.Invoices;

namespace LedgerMatch.Domain.Reconciliation;

/// <summary>An incoming payment that still needs to be reconciled.</summary>
public sealed record TransactionCandidate(
    Guid Id,
    DateOnly BookingDate,
    decimal Amount,
    string? CounterpartyName,
    string? CounterpartyIban,
    string? RemittanceInfo);

/// <summary>An invoice with an outstanding balance, flattened with the customer data the rules need.</summary>
public sealed record InvoiceCandidate(
    Guid Id,
    InvoiceNumber Number,
    Guid CustomerId,
    string CustomerName,
    string? CustomerIban,
    DateOnly IssueDate,
    DateOnly DueDate,
    decimal Outstanding);

/// <summary>Identifies a (transaction, invoice) pair, e.g. one a user already rejected.</summary>
public readonly record struct MatchKey(Guid TransactionId, Guid InvoiceId);
