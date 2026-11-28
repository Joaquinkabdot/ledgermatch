using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Statements;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Reports;

public sealed record InvoiceStatusTotals(InvoiceStatus Status, int Count, decimal Amount, decimal Paid, decimal Outstanding);

public sealed record TransactionStatusTotals(TransactionStatus Status, int Count, decimal Amount);

/// <param name="TotalOverpaid">Money received above invoice totals (to refund or keep as credit).</param>
public sealed record ReconciliationReport(
    IReadOnlyList<InvoiceStatusTotals> Invoices,
    IReadOnlyList<TransactionStatusTotals> Transactions,
    decimal TotalInvoiced,
    decimal TotalPaid,
    decimal TotalOutstanding,
    decimal TotalOverpaid,
    int PendingSuggestions);

internal static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/reports").WithTags("Reports")
            .MapGet("/reconciliation", GetReconciliationReportAsync)
            .WithName("GetReconciliationReport")
            .WithSummary("Totals per invoice status and per transaction status.");

        return app;
    }

    private static async Task<Ok<ReconciliationReport>> GetReconciliationReportAsync(
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var invoiceTotals = await db.Invoices
            .GroupBy(i => i.Status)
            .Select(g => new InvoiceStatusTotals(
                g.Key,
                g.Count(),
                g.Sum(i => i.Amount),
                g.Sum(i => i.PaidAmount),
                g.Sum(i => i.PaidAmount < i.Amount ? i.Amount - i.PaidAmount : 0m)))
            .ToListAsync(cancellationToken);

        var transactionTotals = await db.BankTransactions
            .GroupBy(t => t.Status)
            .Select(g => new TransactionStatusTotals(g.Key, g.Count(), g.Sum(t => t.Amount)))
            .ToListAsync(cancellationToken);

        var totalOverpaid = await db.Invoices
            .Where(i => i.PaidAmount > i.Amount)
            .SumAsync(i => i.PaidAmount - i.Amount, cancellationToken);

        var pendingSuggestions = await db.Matches.CountAsync(m => m.Status == MatchStatus.Suggested, cancellationToken);

        // Report every status, including empty ones, so clients get a stable shape.
        var invoices = Enum.GetValues<InvoiceStatus>()
            .Select(s => invoiceTotals.SingleOrDefault(t => t.Status == s) ?? new InvoiceStatusTotals(s, 0, 0m, 0m, 0m))
            .ToList();
        var transactions = Enum.GetValues<TransactionStatus>()
            .Select(s => transactionTotals.SingleOrDefault(t => t.Status == s) ?? new TransactionStatusTotals(s, 0, 0m))
            .ToList();

        return TypedResults.Ok(new ReconciliationReport(
            invoices,
            transactions,
            invoices.Sum(i => i.Amount),
            invoices.Sum(i => i.Paid),
            invoices.Sum(i => i.Outstanding),
            totalOverpaid,
            pendingSuggestions));
    }
}
