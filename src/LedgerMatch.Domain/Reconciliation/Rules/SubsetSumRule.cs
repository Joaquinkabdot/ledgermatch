using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Domain.Reconciliation.Rules;

/// <summary>
/// Rule 3: one transfer settles several invoices of the same customer. Searches combinations of 2..N of the
/// payer's oldest open invoices whose balances add up exactly to the amount (bounded, see <see cref="SubsetSum"/>).
/// </summary>
public sealed class SubsetSumRule : IMatchingRule
{
    internal const decimal UniqueByIban = 0.90m;
    internal const decimal UniqueByName = 0.85m;
    internal const decimal Ambiguous = 0.65m;

    public MatchRule Rule => MatchRule.MultiInvoiceSubsetSum;

    public RuleMatch? TryMatch(TransactionCandidate transaction, MatchingContext context)
    {
        var payer = context.IdentifyPayer(transaction);
        if (payer is null)
        {
            return null;
        }

        var candidates = context.OpenInvoicesFor(transaction)
            .Where(i => payer.CustomerIds.Contains(i.CustomerId) && context.IsWithinPaymentWindow(transaction, i))
            .Take(context.Options.MaxSubsetCandidates)
            .ToList();

        if (candidates.Count < 2)
        {
            return null;
        }

        var solutions = SubsetSum.FindExact(
            candidates.Select(i => i.Outstanding).ToList(),
            transaction.Amount,
            minItems: 2,
            maxItems: context.Options.MaxInvoicesPerPayment,
            maxSolutions: 2);

        if (solutions.Count == 0)
        {
            return null;
        }

        var confidence = solutions.Count > 1
            ? Ambiguous
            : payer.Evidence == PayerEvidence.Iban ? UniqueByIban : UniqueByName;

        var allocations = solutions[0]
            .Select(index => new Allocation(candidates[index].Id, candidates[index].Outstanding))
            .ToList();

        return new RuleMatch(confidence, allocations);
    }
}
