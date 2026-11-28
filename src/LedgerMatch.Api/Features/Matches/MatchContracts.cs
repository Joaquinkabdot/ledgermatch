using System.Linq.Expressions;
using FluentValidation;
using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Api.Features.Matches;

public sealed record MatchResponse(
    Guid Id,
    Guid TransactionId,
    DateOnly BookingDate,
    decimal TransactionAmount,
    string? CounterpartyName,
    string? RemittanceInfo,
    Guid InvoiceId,
    string InvoiceNumber,
    string CustomerName,
    decimal InvoiceOutstanding,
    decimal Amount,
    MatchRule Rule,
    decimal Confidence,
    MatchStatus Status,
    bool ConfirmedByUser,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt)
{
    internal static readonly Expression<Func<Match, MatchResponse>> Projection = m => new MatchResponse(
        m.Id,
        m.BankTransactionId,
        m.BankTransaction!.BookingDate,
        m.BankTransaction.Amount,
        m.BankTransaction.CounterpartyName,
        m.BankTransaction.RemittanceInfo,
        m.InvoiceId,
        m.Invoice!.Number,
        m.Invoice.Customer!.Name,
        m.Invoice.PaidAmount < m.Invoice.Amount ? m.Invoice.Amount - m.Invoice.PaidAmount : 0m,
        m.Amount,
        m.Rule,
        m.Confidence,
        m.Status,
        m.ConfirmedByUser,
        m.CreatedAt,
        m.DecidedAt);
}

/// <summary>Allocates (part of) an incoming transaction to an invoice by hand.</summary>
public sealed record CreateManualMatchRequest(Guid TransactionId, Guid InvoiceId, decimal Amount);

public sealed record SuggestionListQuery(int Page = 1, int PageSize = 20) : IPagedQuery;

internal sealed class SuggestionListQueryValidator : PagedQueryValidator<SuggestionListQuery>;

internal sealed class CreateManualMatchRequestValidator : AbstractValidator<CreateManualMatchRequest>
{
    public CreateManualMatchRequestValidator()
    {
        RuleFor(r => r.TransactionId).NotEmpty();
        RuleFor(r => r.InvoiceId).NotEmpty();
        RuleFor(r => r.Amount)
            .GreaterThan(0m)
            .Must(a => decimal.Round(a, 2) == a)
            .WithMessage("'Amount' cannot have more than two decimals.");
    }
}
