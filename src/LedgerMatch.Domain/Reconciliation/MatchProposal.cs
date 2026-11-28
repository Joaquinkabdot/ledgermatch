using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Domain.Reconciliation;

public sealed record Allocation(Guid InvoiceId, decimal Amount);

/// <summary>What a single rule concluded for a transaction.</summary>
public sealed record RuleMatch(decimal Confidence, IReadOnlyList<Allocation> Allocations);

public sealed record MatchProposal(
    Guid TransactionId,
    MatchRule Rule,
    decimal Confidence,
    IReadOnlyList<Allocation> Allocations,
    bool AutoAccept);

public sealed record ReconciliationResult(
    IReadOnlyList<MatchProposal> Proposals,
    IReadOnlyList<Guid> UnmatchedTransactionIds);
