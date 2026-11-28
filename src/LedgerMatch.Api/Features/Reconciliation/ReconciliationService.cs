using System.Data.Common;
using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Reconciliation;
using LedgerMatch.Domain.Statements;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LedgerMatch.Api.Features.Reconciliation;

public sealed record ReconciliationRunResponse(
    int TransactionsEvaluated,
    int AutoMatched,
    int Suggested,
    int Unmatched,
    int MatchesCreated,
    IReadOnlyDictionary<MatchRule, int> ProposalsByRule);

/// <summary>
/// Loads unmatched incoming payments and open invoices, runs the pure <see cref="ReconciliationEngine"/> and
/// persists its proposals in a single transaction. A PostgreSQL advisory lock serialises concurrent runs.
/// </summary>
internal sealed partial class ReconciliationService(
    LedgerMatchDbContext db,
    ReconciliationEngine engine,
    TimeProvider clock,
    ILogger<ReconciliationService> logger)
{
    // Arbitrary application-wide key for pg_try_advisory_xact_lock ("LMRECON" in ASCII).
    private const long RunLockKey = 0x4C_4D_52_45_43_4F_4E;

    public async Task<ReconciliationRunResponse> RunAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await TryAcquireRunLockAsync(transaction.GetDbTransaction(), cancellationToken))
        {
            throw new DomainException("Another reconciliation run is in progress. Try again in a moment.");
        }

        var pending = await db.BankTransactions
            .Where(t => t.Status == TransactionStatus.Unmatched)
            .ToListAsync(cancellationToken);

        var invoices = await db.Invoices
            .Include(i => i.Customer)
            .Where(i => i.Status == InvoiceStatus.Open || i.Status == InvoiceStatus.PartiallyPaid)
            .ToListAsync(cancellationToken);

        var pendingIds = pending.Select(t => t.Id).ToList();
        var rejectedPairs = (await db.Matches
                .Where(m => m.Status == MatchStatus.Rejected && pendingIds.Contains(m.BankTransactionId))
                .Select(m => new { m.BankTransactionId, m.InvoiceId })
                .ToListAsync(cancellationToken))
            .Select(m => new MatchKey(m.BankTransactionId, m.InvoiceId))
            .ToHashSet();

        var result = engine.Reconcile(
            pending.Select(ToCandidate),
            invoices.Select(ToCandidate).ToList(),
            rejectedPairs);

        var transactionsById = pending.ToDictionary(t => t.Id);
        var invoicesById = invoices.ToDictionary(i => i.Id);
        var now = clock.GetUtcNow();

        foreach (var proposal in result.Proposals)
        {
            foreach (var allocation in proposal.Allocations)
            {
                db.Matches.Add(Match.Propose(
                    transactionsById[proposal.TransactionId],
                    invoicesById[allocation.InvoiceId],
                    allocation.Amount,
                    proposal.Rule,
                    proposal.Confidence,
                    proposal.AutoAccept,
                    now));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = new ReconciliationRunResponse(
            TransactionsEvaluated: pending.Count(t => t.IsCredit),
            AutoMatched: result.Proposals.Count(p => p.AutoAccept),
            Suggested: result.Proposals.Count(p => !p.AutoAccept),
            Unmatched: result.UnmatchedTransactionIds.Count,
            MatchesCreated: result.Proposals.Sum(p => p.Allocations.Count),
            ProposalsByRule: result.Proposals.GroupBy(p => p.Rule).ToDictionary(g => g.Key, g => g.Count()));

        LogRunCompleted(logger, response.TransactionsEvaluated, response.AutoMatched, response.Suggested, response.Unmatched);
        return response;
    }

    private async Task<bool> TryAcquireRunLockAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT pg_try_advisory_xact_lock(@key)";
        var key = command.CreateParameter();
        key.ParameterName = "key";
        key.Value = RunLockKey;
        command.Parameters.Add(key);

        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    private static TransactionCandidate ToCandidate(BankTransaction t) =>
        new(t.Id, t.BookingDate, t.Amount, t.CounterpartyName, t.CounterpartyIban, t.RemittanceInfo);

    private static InvoiceCandidate ToCandidate(Invoice i) =>
        new(
            i.Id,
            InvoiceNumber.Parse(i.Number),
            i.CustomerId,
            i.Customer!.Name,
            i.Customer.Iban,
            i.IssueDate,
            i.DueDate,
            i.Outstanding);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciliation run evaluated {Evaluated} transactions: {AutoMatched} auto-matched, {Suggested} suggested, {Unmatched} unmatched")]
    private static partial void LogRunCompleted(ILogger logger, int evaluated, int autoMatched, int suggested, int unmatched);
}
