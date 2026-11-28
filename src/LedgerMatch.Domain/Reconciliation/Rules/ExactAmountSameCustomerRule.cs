using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Domain.Reconciliation.Rules;

/// <summary>
/// Rule 2: the payer is a known customer (by IBAN, else by normalized name) and exactly one of its open invoices
/// in the payment window has an outstanding balance equal to the amount. Several candidates make it a suggestion.
/// </summary>
public sealed class ExactAmountSameCustomerRule : IMatchingRule
{
    internal const decimal ByIban = 0.95m;
    internal const decimal ByName = 0.90m;
    internal const decimal Ambiguous = 0.70m;

    public MatchRule Rule => MatchRule.ExactAmountSameCustomer;

    public RuleMatch? TryMatch(TransactionCandidate transaction, MatchingContext context)
    {
        var payer = context.IdentifyPayer(transaction);
        if (payer is null)
        {
            return null;
        }

        var candidates = context.OpenInvoicesFor(transaction)
            .Where(i => payer.CustomerIds.Contains(i.CustomerId)
                        && i.Outstanding == transaction.Amount
                        && context.IsWithinPaymentWindow(transaction, i))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        var confidence = candidates.Count > 1
            ? Ambiguous
            : payer.Evidence == PayerEvidence.Iban ? ByIban : ByName;

        // Candidates are sorted oldest due first: when ambiguous, suggest the invoice that is most overdue.
        return new RuleMatch(confidence, [new Allocation(candidates[0].Id, transaction.Amount)]);
    }
}
