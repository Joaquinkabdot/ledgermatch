namespace LedgerMatch.Domain.Reconciliation;

public sealed record ReconciliationOptions
{
    public const string SectionName = "Reconciliation";

    /// <summary>Proposals with at least this confidence are accepted without human review.</summary>
    public decimal AutoAcceptThreshold { get; init; } = 0.85m;

    /// <summary>Rules 2 to 4 only consider payments booked between the issue date and due date + this many days.</summary>
    public int PaymentWindowDaysAfterDue { get; init; } = 60;

    /// <summary>Rule 3 looks at the oldest N open invoices of the payer (bounds the subset search).</summary>
    public int MaxSubsetCandidates { get; init; } = 12;

    /// <summary>Rule 3 combines at most this many invoices into one payment.</summary>
    public int MaxInvoicesPerPayment { get; init; } = 4;

    /// <summary>Rule 4 ignores customers whose name similarity is below this value.</summary>
    public decimal MinNameSimilarity { get; init; } = 0.80m;
}
