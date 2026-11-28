namespace LedgerMatch.Domain.Matching;

public enum MatchStatus
{
    /// <summary>Confidence below the auto-accept threshold; waiting for a user decision.</summary>
    Suggested,

    /// <summary>Counts towards the invoice's paid amount.</summary>
    Accepted,

    /// <summary>Discarded by a user; the engine will not propose the same pair again.</summary>
    Rejected,
}
