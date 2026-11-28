namespace LedgerMatch.Domain.Statements;

public enum TransactionStatus
{
    /// <summary>Incoming payment without an accepted or pending match.</summary>
    Unmatched,

    /// <summary>At least one match is waiting for a user decision.</summary>
    Suggested,

    /// <summary>At least one match was accepted (automatically or by a user).</summary>
    Matched,

    /// <summary>Outgoing payment (debit); not reconciled against receivables.</summary>
    Ignored,
}
