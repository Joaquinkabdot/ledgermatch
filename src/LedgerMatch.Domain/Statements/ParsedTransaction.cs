namespace LedgerMatch.Domain.Statements;

/// <summary>A bank statement line as produced by a statement parser, before it is persisted.</summary>
/// <param name="Amount">Signed amount: positive for credits (money in), negative for debits.</param>
public sealed record ParsedTransaction(
    DateOnly BookingDate,
    decimal Amount,
    string Currency,
    string? CounterpartyName,
    string? CounterpartyIban,
    string? RemittanceInfo,
    string? BankReference);
