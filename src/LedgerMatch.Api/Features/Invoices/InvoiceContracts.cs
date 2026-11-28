using System.Linq.Expressions;
using FluentValidation;
using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;

namespace LedgerMatch.Api.Features.Invoices;

/// <param name="Number">Invoice number in "YYYY/NNNN" form, e.g. "2026/0042".</param>
/// <param name="Amount">Total amount in EUR including VAT, at most two decimals.</param>
public sealed record CreateInvoiceRequest(string Number, Guid CustomerId, DateOnly IssueDate, DateOnly DueDate, decimal Amount);

public sealed record InvoiceListQuery(
    int Page = 1,
    int PageSize = 20,
    InvoiceStatus? Status = null,
    Guid? CustomerId = null) : IPagedQuery;

public sealed record InvoiceResponse(
    Guid Id,
    string Number,
    Guid CustomerId,
    string CustomerName,
    DateOnly IssueDate,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    decimal Outstanding,
    string Currency,
    InvoiceStatus Status)
{
    internal static readonly Expression<Func<Invoice, InvoiceResponse>> Projection = i => new InvoiceResponse(
        i.Id,
        i.Number,
        i.CustomerId,
        i.Customer!.Name,
        i.IssueDate,
        i.DueDate,
        i.Amount,
        i.PaidAmount,
        i.PaidAmount < i.Amount ? i.Amount - i.PaidAmount : 0m,
        i.Currency,
        i.Status);
}

public sealed record InvoiceMatchResponse(
    Guid MatchId,
    Guid TransactionId,
    DateOnly BookingDate,
    string? CounterpartyName,
    decimal Amount,
    MatchRule Rule,
    decimal Confidence,
    MatchStatus Status,
    bool ConfirmedByUser);

public sealed record InvoiceDetailsResponse(InvoiceResponse Invoice, IReadOnlyList<InvoiceMatchResponse> Matches);

internal sealed class CreateInvoiceRequestValidator : AbstractValidator<CreateInvoiceRequest>
{
    public CreateInvoiceRequestValidator()
    {
        RuleFor(r => r.Number)
            .NotEmpty()
            .Must(n => InvoiceNumber.TryParse(n, out _))
            .WithMessage("'Number' must look like YYYY/NNNN, e.g. 2026/0042.");
        RuleFor(r => r.CustomerId).NotEmpty();
        RuleFor(r => r.Amount)
            .GreaterThan(0m)
            .LessThan(1_000_000_000m)
            .Must(a => decimal.Round(a, 2) == a)
            .WithMessage("'Amount' cannot have more than two decimals.");
        RuleFor(r => r.DueDate)
            .GreaterThanOrEqualTo(r => r.IssueDate)
            .WithMessage("'Due Date' cannot be earlier than 'Issue Date'.");
    }
}

internal sealed class InvoiceListQueryValidator : PagedQueryValidator<InvoiceListQuery>;
