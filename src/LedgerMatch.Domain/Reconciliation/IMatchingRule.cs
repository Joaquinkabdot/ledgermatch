using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Domain.Reconciliation;

public interface IMatchingRule
{
    MatchRule Rule { get; }

    /// <summary>Returns a match for the transaction, or null when the rule does not apply.</summary>
    RuleMatch? TryMatch(TransactionCandidate transaction, MatchingContext context);
}
