namespace LedgerMatch.Infrastructure.Statements;

/// <summary>The uploaded statement could not be read. Imports are all-or-nothing, so no line was stored.</summary>
public sealed class StatementParseException(IReadOnlyList<string> errors)
    : Exception($"The statement could not be parsed: {string.Join("; ", errors.Take(3))}")
{
    public IReadOnlyList<string> Errors { get; } = errors;

    public StatementParseException(string error)
        : this([error])
    {
    }
}
