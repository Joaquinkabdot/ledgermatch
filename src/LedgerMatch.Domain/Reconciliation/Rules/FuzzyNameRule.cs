using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Text;

namespace LedgerMatch.Domain.Reconciliation.Rules;

/// <summary>
/// Rule 4: the counterparty name only resembles a customer ("CONSTR. PENYA" vs "Construcciones Peña S.L.") and the
/// amount equals one of that customer's open balances. Confidence is the similarity scaled by
/// <see cref="ConfidenceFactor"/>, so with the default threshold these always need human confirmation.
/// </summary>
public sealed class FuzzyNameRule : IMatchingRule
{
    internal const decimal ConfidenceFactor = 0.80m;

    public MatchRule Rule => MatchRule.FuzzyName;

    public RuleMatch? TryMatch(TransactionCandidate transaction, MatchingContext context)
    {
        var payerName = NameNormalizer.Normalize(transaction.CounterpartyName);
        if (payerName.Length == 0)
        {
            return null;
        }

        var best = context.OpenInvoicesFor(transaction)
            .Where(i => i.Outstanding == transaction.Amount && context.IsWithinPaymentWindow(transaction, i))
            .Select(i => new
            {
                Invoice = i,
                Similarity = StringSimilarity.NameSimilarity(payerName, context.NormalizedCustomerName(i.CustomerId)),
            })
            .Where(c => c.Similarity >= context.Options.MinNameSimilarity)
            .OrderByDescending(c => c.Similarity)
            .FirstOrDefault(); // stable sort: ties keep the oldest due date first

        return best is null
            ? null
            : new RuleMatch(
                decimal.Round(best.Similarity * ConfidenceFactor, 3),
                [new Allocation(best.Invoice.Id, transaction.Amount)]);
    }
}
