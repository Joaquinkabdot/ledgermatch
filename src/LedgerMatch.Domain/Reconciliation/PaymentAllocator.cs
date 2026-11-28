namespace LedgerMatch.Domain.Reconciliation;

internal static class PaymentAllocator
{
    /// <summary>
    /// Settles the invoices in the given order. Each invoice receives up to its outstanding balance; whatever is
    /// left after the last invoice is allocated to it as an overpayment so the transaction is fully accounted for.
    /// </summary>
    public static IReadOnlyList<Allocation> Allocate(decimal amount, IReadOnlyList<InvoiceCandidate> invoices)
    {
        var allocations = new List<Allocation>(invoices.Count);
        var remaining = amount;
        for (var i = 0; i < invoices.Count && remaining > 0m; i++)
        {
            var isLast = i == invoices.Count - 1;
            var share = isLast ? remaining : Math.Min(remaining, invoices[i].Outstanding);
            allocations.Add(new Allocation(invoices[i].Id, share));
            remaining -= share;
        }

        return allocations;
    }
}
