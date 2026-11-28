using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Invoices;

internal static class InvoiceEndpoints
{
    public static IEndpointRouteBuilder MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/invoices").WithTags("Invoices");

        group.MapGet("/", ListAsync)
            .WithName("ListInvoices")
            .WithSummary("List invoices, filtered by status and/or customer, oldest due date first.")
            .WithValidation<InvoiceListQuery>();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetInvoice")
            .WithSummary("Get an invoice with every match (accepted, suggested or rejected) against it.");

        group.MapPost("/", CreateAsync)
            .WithName("CreateInvoice")
            .WithSummary("Issue an invoice for an existing customer.")
            .WithValidation<CreateInvoiceRequest>();

        return app;
    }

    private static async Task<Ok<PagedResponse<InvoiceResponse>>> ListAsync(
        [AsParameters] InvoiceListQuery query,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var invoices = db.Invoices.AsNoTracking();
        if (query.Status is { } status)
        {
            invoices = invoices.Where(i => i.Status == status);
        }

        if (query.CustomerId is { } customerId)
        {
            invoices = invoices.Where(i => i.CustomerId == customerId);
        }

        var page = await invoices
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.Number)
            .ToPagedResponseAsync(query, InvoiceResponse.Projection, cancellationToken);

        return TypedResults.Ok(page);
    }

    private static async Task<Results<Ok<InvoiceDetailsResponse>, NotFound>> GetAsync(
        Guid id,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(InvoiceResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);

        if (invoice is null)
        {
            return TypedResults.NotFound();
        }

        var matches = await db.Matches
            .AsNoTracking()
            .Where(m => m.InvoiceId == id)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new InvoiceMatchResponse(
                m.Id,
                m.BankTransactionId,
                m.BankTransaction!.BookingDate,
                m.BankTransaction.CounterpartyName,
                m.Amount,
                m.Rule,
                m.Confidence,
                m.Status,
                m.ConfirmedByUser))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new InvoiceDetailsResponse(invoice, matches));
    }

    private static async Task<Results<CreatedAtRoute<InvoiceResponse>, ValidationProblem>> CreateAsync(
        CreateInvoiceRequest request,
        LedgerMatchDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);
        if (customer is null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["customerId"] = [$"Customer '{request.CustomerId}' does not exist."],
            });
        }

        var number = InvoiceNumber.Parse(request.Number);
        var canonicalNumber = number.ToString();
        if (await db.Invoices.AnyAsync(i => i.Number == canonicalNumber, cancellationToken))
        {
            throw new DomainException($"Invoice {canonicalNumber} already exists.");
        }

        var invoice = Invoice.Issue(number, customer.Id, request.IssueDate, request.DueDate, request.Amount, clock.GetUtcNow());
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(cancellationToken);

        var response = new InvoiceResponse(
            invoice.Id,
            invoice.Number,
            customer.Id,
            customer.Name,
            invoice.IssueDate,
            invoice.DueDate,
            invoice.Amount,
            invoice.PaidAmount,
            invoice.Outstanding,
            invoice.Currency,
            invoice.Status);

        return TypedResults.CreatedAtRoute(response, "GetInvoice", new { id = invoice.Id });
    }
}
