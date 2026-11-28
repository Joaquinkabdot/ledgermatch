namespace LedgerMatch.Domain.Statements;

public sealed class BankStatement
{
    private readonly List<BankTransaction> _transactions = [];

    // Used by EF Core (constructor binding); application code goes through Import.
    private BankStatement(Guid id, string fileName, string contentHash, StatementFormat format, DateTimeOffset importedAt)
    {
        Id = id;
        FileName = fileName;
        ContentHash = contentHash;
        Format = format;
        ImportedAt = importedAt;
    }

    public Guid Id { get; private set; }
    public string FileName { get; private set; }

    /// <summary>SHA-256 of the raw file; a unique index makes re-imports idempotent.</summary>
    public string ContentHash { get; private set; }

    public StatementFormat Format { get; private set; }
    public DateTimeOffset ImportedAt { get; private set; }
    public IReadOnlyList<BankTransaction> Transactions => _transactions;

    public static BankStatement Import(
        string fileName,
        string contentHash,
        StatementFormat format,
        IEnumerable<ParsedTransaction> lines,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentHash);

        var statement = new BankStatement(Guid.NewGuid(), fileName, contentHash, format, now);
        statement._transactions.AddRange(lines.Select(line => BankTransaction.FromParsed(statement.Id, line)));
        return statement;
    }
}
