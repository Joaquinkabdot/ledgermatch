using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Text;

namespace LedgerMatch.Domain.Reconciliation.Rules;

/// <summary>
/// Rule 1: the remittance text references one or more invoices ("FRA 2026/0042", "INV-42", "fras 41 y 42").
/// The amount is spread over the referenced invoices (oldest due first); any excess becomes an overpayment.
/// </summary>
public sealed class InvoiceReferenceRule : IMatchingRule
{
    internal const decimal QualifiedExactAmount = 1.00m;
    internal const decimal QualifiedAmountMismatch = 0.90m;
    internal const decimal UnqualifiedExactAmount = 0.90m;
    internal const decimal UnqualifiedAmountMismatch = 0.60m;

    public MatchRule Rule => MatchRule.InvoiceReference;

    public RuleMatch? TryMatch(TransactionCandidate transaction, MatchingContext context)
    {
        var references = InvoiceReferenceExtractor.Extract(transaction.RemittanceInfo);
        if (references.Count == 0)
        {
            return null;
        }

        var open = context.OpenInvoicesFor(transaction);
        var payer = context.IdentifyPayer(transaction);
        var found = new List<InvoiceCandidate>();
        var allQualified = true;

        foreach (var reference in references)
        {
            var hits = open
                .Where(i => i.Number.Sequence == reference.Sequence && (reference.Year is null || i.Number.Year == reference.Year))
                .ToList();

            // A short reference such as "INV-42" can be ambiguous across years or customers; the payer breaks ties.
            if (hits.Count > 1 && payer is not null)
            {
                hits = hits.Where(i => payer.CustomerIds.Contains(i.CustomerId)).ToList();
            }

            if (hits.Count != 1 || found.Any(i => i.Id == hits[0].Id))
            {
                continue;
            }

            found.Add(hits[0]);
            var paidByOwner = payer?.CustomerIds.Contains(hits[0].CustomerId) ?? false;
            allQualified &= reference.IsFullyQualified || paidByOwner;
        }

        if (found.Count == 0)
        {
            return null;
        }

        var invoices = found.OrderBy(i => i.DueDate).ThenBy(i => i.Number.Year).ThenBy(i => i.Number.Sequence).ToList();
        var exactAmount = transaction.Amount == invoices.Sum(i => i.Outstanding);
        var confidence = (allQualified, exactAmount) switch
        {
            (true, true) => QualifiedExactAmount,
            (true, false) => QualifiedAmountMismatch,
            (false, true) => UnqualifiedExactAmount,
            (false, false) => UnqualifiedAmountMismatch,
        };

        return new RuleMatch(confidence, PaymentAllocator.Allocate(transaction.Amount, invoices));
    }
}
