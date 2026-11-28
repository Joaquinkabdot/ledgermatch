using System.Security.Cryptography;
using LedgerMatch.Domain.Statements;
using LedgerMatch.Infrastructure.Persistence;
using LedgerMatch.Infrastructure.Statements;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LedgerMatch.Api.Features.Statements;

/// <summary>
/// Imports a bank statement atomically. The SHA-256 of the raw bytes identifies the file, so uploading the
/// same export twice (or two concurrent uploads of it) stores it once and returns the original import.
/// </summary>
internal sealed partial class StatementImportService(
    LedgerMatchDbContext db,
    StatementParser parser,
    TimeProvider clock,
    ILogger<StatementImportService> logger)
{
    private const int MaxFileNameLength = 255;

    public async Task<StatementImportResponse> ImportAsync(
        string fileName,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexString(SHA256.HashData(content.Span)).ToLowerInvariant();

        if (await FindExistingAsync(hash, cancellationToken) is { } existing)
        {
            LogDuplicate(logger, existing.StatementId, hash);
            return existing;
        }

        var parsed = parser.Parse(fileName, content);
        var statement = BankStatement.Import(SanitizeFileName(fileName), hash, parsed.Format, parsed.Transactions, clock.GetUtcNow());
        db.BankStatements.Add(statement);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Lost a race against an identical concurrent upload: return the winner's import.
            db.ChangeTracker.Clear();
            return await FindExistingAsync(hash, cancellationToken) ?? throw new InvalidOperationException("Statement vanished after a duplicate-key error.", ex);
        }

        var credits = statement.Transactions.Where(t => t.IsCredit).ToList();
        LogImported(logger, statement.Id, statement.Format, statement.Transactions.Count, credits.Count);

        return new StatementImportResponse(
            statement.Id,
            statement.FileName,
            statement.Format,
            statement.Transactions.Count,
            credits.Count,
            credits.Sum(t => t.Amount),
            AlreadyImported: false);
    }

    private Task<StatementImportResponse?> FindExistingAsync(string hash, CancellationToken cancellationToken) =>
        db.BankStatements
            .AsNoTracking()
            .Where(s => s.ContentHash == hash)
            .Select(s => new StatementImportResponse(
                s.Id,
                s.FileName,
                s.Format,
                s.Transactions.Count,
                s.Transactions.Count(t => t.Amount > 0m),
                s.Transactions.Where(t => t.Amount > 0m).Sum(t => t.Amount),
                true))
            .SingleOrDefaultAsync(cancellationToken);

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        name = string.IsNullOrWhiteSpace(name) ? "statement" : name;
        return name.Length <= MaxFileNameLength ? name : name[..MaxFileNameLength];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Statement {StatementId} imported as {Format}: {TransactionCount} transactions, {CreditCount} credits")]
    private static partial void LogImported(ILogger logger, Guid statementId, StatementFormat format, int transactionCount, int creditCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Statement with hash {ContentHash} already imported as {StatementId}; skipping")]
    private static partial void LogDuplicate(ILogger logger, Guid statementId, string contentHash);
}
