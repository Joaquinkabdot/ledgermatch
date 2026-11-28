namespace LedgerMatch.Domain.Common;

/// <summary>
/// Raised when an operation would violate a business invariant (e.g. confirming an already rejected match).
/// </summary>
public sealed class DomainException(string message) : Exception(message);
