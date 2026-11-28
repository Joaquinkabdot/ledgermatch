using System.Linq.Expressions;
using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Statements;

namespace LedgerMatch.Api.Features.Statements;

/// <param name="AlreadyImported">True when the same file (by SHA-256) had been imported before; nothing was added.</param>
public sealed record StatementImportResponse(
    Guid StatementId,
    string FileName,
    StatementFormat Format,
    int TransactionCount,
    int CreditCount,
    decimal TotalCredits,
    bool AlreadyImported);

public sealed record StatementResponse(
    Guid Id,
    string FileName,
    StatementFormat Format,
    DateTimeOffset ImportedAt,
    int TransactionCount)
{
    internal static readonly Expression<Func<BankStatement, StatementResponse>> Projection =
        s => new StatementResponse(s.Id, s.FileName, s.Format, s.ImportedAt, s.Transactions.Count);
}

public sealed record TransactionResponse(
    Guid Id,
    Guid StatementId,
    DateOnly BookingDate,
    decimal Amount,
    string Currency,
    string? CounterpartyName,
    string? CounterpartyIban,
    string? RemittanceInfo,
    string? BankReference,
    TransactionStatus Status)
{
    internal static readonly Expression<Func<BankTransaction, TransactionResponse>> Projection = t => new TransactionResponse(
        t.Id,
        t.BankStatementId,
        t.BookingDate,
        t.Amount,
        t.Currency,
        t.CounterpartyName,
        t.CounterpartyIban,
        t.RemittanceInfo,
        t.BankReference,
        t.Status);
}

public sealed record StatementListQuery(int Page = 1, int PageSize = 20) : IPagedQuery;

public sealed record TransactionListQuery(
    int Page = 1,
    int PageSize = 20,
    TransactionStatus? Status = null,
    Guid? StatementId = null) : IPagedQuery;

internal sealed class StatementListQueryValidator : PagedQueryValidator<StatementListQuery>;

internal sealed class TransactionListQueryValidator : PagedQueryValidator<TransactionListQuery>;
