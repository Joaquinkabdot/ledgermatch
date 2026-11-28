using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Text;

namespace LedgerMatch.Domain.Statements;

public sealed class BankTransaction
{
    // Used by EF Core (constructor binding).
    private BankTransaction(
        Guid id,
        Guid bankStatementId,
        DateOnly bookingDate,
        decimal amount,
        string currency,
        string? counterpartyName,
        string? counterpartyIban,
        string? remittanceInfo,
        string? bankReference,
        TransactionStatus status)
    {
        Id = id;
        BankStatementId = bankStatementId;
        BookingDate = bookingDate;
        Amount = amount;
        Currency = currency;
        CounterpartyName = counterpartyName;
        CounterpartyIban = counterpartyIban;
        RemittanceInfo = remittanceInfo;
        BankReference = bankReference;
        Status = status;
    }

    public Guid Id { get; private set; }
    public Guid BankStatementId { get; private set; }
    public DateOnly BookingDate { get; private set; }

    /// <summary>Signed amount: positive for credits, negative for debits.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; }
    public string? CounterpartyName { get; private set; }
    public string? CounterpartyIban { get; private set; }
    public string? RemittanceInfo { get; private set; }
    public string? BankReference { get; private set; }
    public TransactionStatus Status { get; private set; }

    /// <summary>Optimistic concurrency token (mapped to PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public bool IsCredit => Amount > 0m;

    internal static BankTransaction FromParsed(Guid statementId, ParsedTransaction parsed)
    {
        if (!string.Equals(parsed.Currency, Common.Currency.Euro, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException($"Only {Common.Currency.Euro} transactions are supported (found '{parsed.Currency}').");
        }

        return new BankTransaction(
            Guid.NewGuid(),
            statementId,
            parsed.BookingDate,
            decimal.Round(parsed.Amount, 2, MidpointRounding.ToEven),
            Common.Currency.Euro,
            parsed.CounterpartyName?.Trim(),
            IbanNormalizer.Normalize(parsed.CounterpartyIban),
            parsed.RemittanceInfo?.Trim(),
            parsed.BankReference?.Trim(),
            parsed.Amount > 0m ? TransactionStatus.Unmatched : TransactionStatus.Ignored);
    }

    public void MarkSuggested()
    {
        EnsureCredit();
        if (Status is not (TransactionStatus.Unmatched or TransactionStatus.Suggested))
        {
            throw new DomainException($"Transaction {Id} is {Status} and cannot receive new suggestions.");
        }

        Status = TransactionStatus.Suggested;
    }

    public void MarkMatched()
    {
        EnsureCredit();
        Status = TransactionStatus.Matched;
    }

    /// <summary>Called after a suggestion is rejected; keeps the status if other matches are still alive.</summary>
    public void Reevaluate(bool hasAcceptedMatches, bool hasPendingSuggestions)
    {
        EnsureCredit();
        Status = (hasAcceptedMatches, hasPendingSuggestions) switch
        {
            (true, _) => TransactionStatus.Matched,
            (false, true) => TransactionStatus.Suggested,
            _ => TransactionStatus.Unmatched,
        };
    }

    private void EnsureCredit()
    {
        if (!IsCredit)
        {
            throw new DomainException($"Transaction {Id} is a debit and cannot be reconciled.");
        }
    }
}
