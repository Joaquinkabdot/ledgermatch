using LedgerMatch.Domain.Reconciliation.Rules;

namespace LedgerMatch.Domain.Reconciliation;

/// <summary>
/// Pure reconciliation engine: no I/O, no clock, deterministic for a given input. Transactions are processed in
/// booking-date order and each one is offered to the rules in order; the first rule that matches wins.
/// Auto-accepted proposals reduce the invoices' balances for the rest of the run, so two payments cannot both
/// settle the same invoice in full.
/// </summary>
public sealed class ReconciliationEngine(IReadOnlyList<IMatchingRule> rules, ReconciliationOptions options)
{
    public ReconciliationEngine(ReconciliationOptions options)
        : this(DefaultRules, options)
    {
    }

    /// <summary>The rules in evaluation order: strongest evidence first.</summary>
    public static IReadOnlyList<IMatchingRule> DefaultRules { get; } =
    [
        new InvoiceReferenceRule(),
        new ExactAmountSameCustomerRule(),
        new SubsetSumRule(),
        new FuzzyNameRule(),
    ];

    public ReconciliationResult Reconcile(
        IEnumerable<TransactionCandidate> transactions,
        IReadOnlyList<InvoiceCandidate> openInvoices,
        IReadOnlySet<MatchKey> rejectedPairs)
    {
        var context = new MatchingContext(openInvoices, rejectedPairs, options);
        var proposals = new List<MatchProposal>();
        var unmatched = new List<Guid>();

        foreach (var transaction in transactions.Where(t => t.Amount > 0m).OrderBy(t => t.BookingDate))
        {
            var proposal = Evaluate(transaction, context);
            if (proposal is null)
            {
                unmatched.Add(transaction.Id);
                continue;
            }

            if (proposal.AutoAccept)
            {
                context.Apply(proposal.Allocations);
            }

            proposals.Add(proposal);
        }

        return new ReconciliationResult(proposals, unmatched);
    }

    private MatchProposal? Evaluate(TransactionCandidate transaction, MatchingContext context)
    {
        foreach (var rule in rules)
        {
            if (rule.TryMatch(transaction, context) is { } match)
            {
                return new MatchProposal(
                    transaction.Id,
                    rule.Rule,
                    match.Confidence,
                    match.Allocations,
                    AutoAccept: match.Confidence >= options.AutoAcceptThreshold);
            }
        }

        return null;
    }
}
