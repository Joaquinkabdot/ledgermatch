using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Customers;
using LedgerMatch.Domain.Text;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Customers;

internal static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customers").WithTags("Customers");

        group.MapGet("/", ListAsync)
            .WithName("ListCustomers")
            .WithSummary("List customers, optionally filtered by name.")
            .WithValidation<CustomerListQuery>();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetCustomer")
            .WithSummary("Get a customer by id.");

        group.MapPost("/", CreateAsync)
            .WithName("CreateCustomer")
            .WithSummary("Create a customer.")
            .WithValidation<CustomerRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateCustomer")
            .WithSummary("Update a customer's name and IBAN.")
            .WithValidation<CustomerRequest>();

        return app;
    }

    private static async Task<Ok<PagedResponse<CustomerResponse>>> ListAsync(
        [AsParameters] CustomerListQuery query,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var customers = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = NameNormalizer.Normalize(query.Search);
            customers = customers.Where(c => c.NormalizedName.Contains(term));
        }

        var page = await customers
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToPagedResponseAsync(query, CustomerResponse.Projection, cancellationToken);

        return TypedResults.Ok(page);
    }

    private static async Task<Results<Ok<CustomerResponse>, NotFound>> GetAsync(
        Guid id,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(CustomerResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);

        return customer is null ? TypedResults.NotFound() : TypedResults.Ok(customer);
    }

    private static async Task<CreatedAtRoute<CustomerResponse>> CreateAsync(
        CustomerRequest request,
        LedgerMatchDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var customer = Customer.Create(request.Name, request.Iban, clock.GetUtcNow());
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.CreatedAtRoute(CustomerResponse.From(customer), "GetCustomer", new { id = customer.Id });
    }

    private static async Task<Results<Ok<CustomerResponse>, NotFound>> UpdateAsync(
        Guid id,
        CustomerRequest request,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return TypedResults.NotFound();
        }

        customer.Update(request.Name, request.Iban);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(CustomerResponse.From(customer));
    }
}
