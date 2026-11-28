using System.Linq.Expressions;
using FluentValidation;
using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Customers;
using LedgerMatch.Domain.Text;

namespace LedgerMatch.Api.Features.Customers;

/// <param name="Name">Legal or trade name, as it appears on invoices.</param>
/// <param name="Iban">Account the customer pays from, if known. Greatly improves matching.</param>
public sealed record CustomerRequest(string Name, string? Iban);

public sealed record CustomerListQuery(int Page = 1, int PageSize = 20, string? Search = null) : IPagedQuery;

public sealed record CustomerResponse(Guid Id, string Name, string? Iban, DateTimeOffset CreatedAt)
{
    internal static readonly Expression<Func<Customer, CustomerResponse>> Projection =
        c => new CustomerResponse(c.Id, c.Name, c.Iban, c.CreatedAt);

    private static readonly Func<Customer, CustomerResponse> Map = Projection.Compile();

    internal static CustomerResponse From(Customer customer) => Map(customer);
}

internal sealed class CustomerRequestValidator : AbstractValidator<CustomerRequest>
{
    public CustomerRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Iban)
            .Must(IbanNormalizer.IsValid)
            .When(r => !string.IsNullOrWhiteSpace(r.Iban))
            .WithMessage("'Iban' is not a valid IBAN.");
    }
}

internal sealed class CustomerListQueryValidator : PagedQueryValidator<CustomerListQuery>
{
    public CustomerListQueryValidator() => RuleFor(q => q.Search).MaximumLength(200);
}
