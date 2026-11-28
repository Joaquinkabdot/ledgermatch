using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Matches;

/// <summary>Human decisions on matches: confirm or reject a suggestion, or create a manual match.</summary>
internal sealed partial class MatchDecisionService(
    LedgerMatchDbContext db,
    TimeProvider clock,
    ILogger<MatchDecisionService> logger)
{
    /// <returns>The id of the confirmed match, or null when it does not exist.</returns>
    public async Task<Guid?> ConfirmAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var match = await LoadAsync(matchId, cancellationToken);
        if (match is null)
        {
            return null;
        }

        match.Confirm(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        LogDecision(logger, match.Id, MatchStatus.Accepted);
        return match.Id;
    }

    /// <returns>The id of the rejected match, or null when it does not exist.</returns>
    public async Task<Guid?> RejectAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var match = await LoadAsync(matchId, cancellationToken);
        if (match is null)
        {
            return null;
        }

        match.Reject(clock.GetUtcNow());

        var siblingStatuses = await db.Matches
            .Where(m => m.BankTransactionId == match.BankTransactionId && m.Id != match.Id)
            .Select(m => m.Status)
            .ToListAsync(cancellationToken);

        match.BankTransaction!.Reevaluate(
            hasAcceptedMatches: siblingStatuses.Contains(MatchStatus.Accepted),
            hasPendingSuggestions: siblingStatuses.Contains(MatchStatus.Suggested));

        await db.SaveChangesAsync(cancellationToken);
        LogDecision(logger, match.Id, MatchStatus.Rejected);
        return match.Id;
    }

    /// <returns>The id of the new match, or null when the transaction or the invoice does not exist.</returns>
    public async Task<Guid?> CreateManualAsync(CreateManualMatchRequest request, CancellationToken cancellationToken)
    {
        var transaction = await db.BankTransactions.SingleOrDefaultAsync(t => t.Id == request.TransactionId, cancellationToken);
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == request.InvoiceId, cancellationToken);
        if (transaction is null || invoice is null)
        {
            return null;
        }

        var allocated = await db.Matches
            .Where(m => m.BankTransactionId == transaction.Id && m.Status == MatchStatus.Accepted)
            .SumAsync(m => m.Amount, cancellationToken);

        var unallocated = transaction.Amount - allocated;
        if (transaction.IsCredit && request.Amount > unallocated)
        {
            throw new DomainException($"Only {unallocated:0.00} EUR of transaction {transaction.Id} is still unallocated.");
        }

        var match = Match.Manual(transaction, invoice, request.Amount, clock.GetUtcNow());
        db.Matches.Add(match);
        await db.SaveChangesAsync(cancellationToken);
        LogDecision(logger, match.Id, MatchStatus.Accepted);
        return match.Id;
    }

    private Task<Match?> LoadAsync(Guid matchId, CancellationToken cancellationToken) =>
        db.Matches
            .Include(m => m.BankTransaction)
            .Include(m => m.Invoice)
            .SingleOrDefaultAsync(m => m.Id == matchId, cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Match {MatchId} is now {Status} by user decision")]
    private static partial void LogDecision(ILogger logger, Guid matchId, MatchStatus status);
}
