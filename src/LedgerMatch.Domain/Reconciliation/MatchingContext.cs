using LedgerMatch.Domain.Text;

namespace LedgerMatch.Domain.Reconciliation;

public enum PayerEvidence
{
    Iban,
    Name,
}

/// <summary>The customers a transaction was attributed to, and how.</summary>
public sealed record PayerIdentification(IReadOnlySet<Guid> CustomerIds, PayerEvidence Evidence);

/// <summary>
/// State shared by the rules during one reconciliation run: the remaining balance of every invoice (reduced as
/// proposals are auto-accepted), the pairs users rejected and customer lookups by IBAN and normalized name.
/// </summary>
public sealed class MatchingContext
{
    private readonly IReadOnlyList<InvoiceCandidate> _invoices;
    private readonly Dictionary<Guid, decimal> _outstanding;
    private readonly IReadOnlySet<MatchKey> _rejected;
    private readonly Dictionary<Guid, string> _normalizedCustomerNames;
    private readonly ILookup<string, Guid> _customersByIban;
    private readonly ILookup<string, Guid> _customersByName;

    public MatchingContext(
        IReadOnlyList<InvoiceCandidate> invoices,
        IReadOnlySet<MatchKey> rejected,
        ReconciliationOptions options)
    {
        _invoices = invoices;
        _rejected = rejected;
        Options = options;
        _outstanding = invoices.ToDictionary(i => i.Id, i => i.Outstanding);

        var customers = invoices
            .GroupBy(i => i.CustomerId)
            .Select(g => new
            {
                Id = g.Key,
                Name = NameNormalizer.Normalize(g.First().CustomerName),
                Iban = IbanNormalizer.Normalize(g.First().CustomerIban),
            })
            .ToList();

        _normalizedCustomerNames = customers.ToDictionary(c => c.Id, c => c.Name);
        _customersByIban = customers
            .Where(c => c.Iban is not null)
            .ToLookup(c => c.Iban!, c => c.Id, StringComparer.Ordinal);
        _customersByName = customers
            .Where(c => c.Name.Length > 0)
            .ToLookup(c => c.Name, c => c.Id, StringComparer.Ordinal);
    }

    public ReconciliationOptions Options { get; }

    /// <summary>Invoices that still have a balance and were not rejected for this transaction, oldest due first.</summary>
    public IReadOnlyList<InvoiceCandidate> OpenInvoicesFor(TransactionCandidate transaction) =>
        _invoices
            .Where(i => _outstanding[i.Id] > 0m && !_rejected.Contains(new MatchKey(transaction.Id, i.Id)))
            .Select(i => i with { Outstanding = _outstanding[i.Id] })
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.Number.Year)
            .ThenBy(i => i.Number.Sequence)
            .ToList();

    /// <summary>Attributes the payment to a customer by IBAN first, then by exact normalized name.</summary>
    public PayerIdentification? IdentifyPayer(TransactionCandidate transaction)
    {
        var iban = IbanNormalizer.Normalize(transaction.CounterpartyIban);
        if (iban is not null && _customersByIban.Contains(iban))
        {
            return new PayerIdentification(_customersByIban[iban].ToHashSet(), PayerEvidence.Iban);
        }

        var name = NameNormalizer.Normalize(transaction.CounterpartyName);
        if (name.Length > 0 && _customersByName.Contains(name))
        {
            return new PayerIdentification(_customersByName[name].ToHashSet(), PayerEvidence.Name);
        }

        return null;
    }

    public string NormalizedCustomerName(Guid customerId) => _normalizedCustomerNames[customerId];

    public bool IsWithinPaymentWindow(TransactionCandidate transaction, InvoiceCandidate invoice) =>
        transaction.BookingDate >= invoice.IssueDate &&
        transaction.BookingDate <= invoice.DueDate.AddDays(Options.PaymentWindowDaysAfterDue);

    internal void Apply(IEnumerable<Allocation> allocations)
    {
        foreach (var allocation in allocations)
        {
            _outstanding[allocation.InvoiceId] = Math.Max(0m, _outstanding[allocation.InvoiceId] - allocation.Amount);
        }
    }
}
