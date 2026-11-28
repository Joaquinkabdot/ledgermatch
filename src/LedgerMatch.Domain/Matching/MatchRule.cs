namespace LedgerMatch.Domain.Matching;

/// <summary>The rule that produced a match. Declaration order is the evaluation order of the engine.</summary>
public enum MatchRule
{
    InvoiceReference,
    ExactAmountSameCustomer,
    MultiInvoiceSubsetSum,
    FuzzyName,
    Manual,
}
