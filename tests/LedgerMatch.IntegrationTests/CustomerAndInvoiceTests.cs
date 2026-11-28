using System.Net;
using LedgerMatch.Api.Common;
using LedgerMatch.Api.Features.Customers;
using LedgerMatch.Api.Features.Invoices;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.IntegrationTests.Infrastructure;

namespace LedgerMatch.IntegrationTests;

public sealed class CustomerAndInvoiceTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [IntegrationFact]
    public async Task Creates_reads_and_updates_a_customer()
    {
        var created = await Client.PostJsonAsync("/api/customers", new CustomerRequest("Construcciones Peña S.L.", "es91 2100 0418 4502 0005 1332"));
        var customer = await created.ReadAsAsync<CustomerResponse>(HttpStatusCode.Created);

        created.Headers.Location!.ToString().Should().EndWith($"/api/customers/{customer.Id}");
        customer.Iban.Should().Be("ES9121000418450200051332");

        var updated = await Client.PutJsonAsync($"/api/customers/{customer.Id}", new CustomerRequest("Construcciones Peña e Hijos S.L.", null));
        (await updated.ReadAsAsync<CustomerResponse>()).Name.Should().Be("Construcciones Peña e Hijos S.L.");

        var fetched = await (await Client.GetAsync($"/api/customers/{customer.Id}")).ReadAsAsync<CustomerResponse>();
        fetched.Iban.Should().BeNull();
    }

    [IntegrationFact]
    public async Task Rejects_invalid_customers_with_validation_problems()
    {
        var response = await Client.PostJsonAsync("/api/customers", new CustomerRequest("", "ES00 1234"));

        var problem = await response.ReadValidationProblemAsync();
        problem.Errors.Keys.Should().BeEquivalentTo("name", "iban");
    }

    [IntegrationFact]
    public async Task Missing_resources_return_404()
    {
        (await Client.GetAsync($"/api/customers/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/invoices/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PutJsonAsync($"/api/customers/{Guid.NewGuid()}", new CustomerRequest("X", null)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [IntegrationFact]
    public async Task Lists_are_paginated_and_searchable()
    {
        foreach (var name in new[] { "Alfa SL", "Beta SA", "Gamma Peña SL" })
        {
            await SampleData.CreateCustomerAsync(Client, name, null);
        }

        var first = await (await Client.GetAsync("/api/customers?page=1&pageSize=2")).ReadAsAsync<PagedResponse<CustomerResponse>>();
        var second = await (await Client.GetAsync("/api/customers?page=2&pageSize=2")).ReadAsAsync<PagedResponse<CustomerResponse>>();
        var search = await (await Client.GetAsync("/api/customers?search=pena")).ReadAsAsync<PagedResponse<CustomerResponse>>();

        first.Items.Select(c => c.Name).Should().Equal("Alfa SL", "Beta SA");
        first.TotalCount.Should().Be(3);
        first.TotalPages.Should().Be(2);
        second.Items.Should().ContainSingle().Which.Name.Should().Be("Gamma Peña SL");
        search.Items.Should().ContainSingle().Which.Name.Should().Be("Gamma Peña SL");
    }

    [IntegrationTheory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task Rejects_invalid_paging(string query)
    {
        var problem = await (await Client.GetAsync($"/api/invoices?{query}")).ReadValidationProblemAsync();

        problem.Errors.Should().NotBeEmpty();
    }

    [IntegrationFact]
    public async Task Creates_an_invoice_with_a_canonical_number()
    {
        var customer = await SampleData.CreateCustomerAsync(Client, "Alfa SL", null);

        var response = await Client.PostJsonAsync("/api/invoices", new CreateInvoiceRequest("2026/42", customer, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 1210.50m));
        var invoice = await response.ReadAsAsync<InvoiceResponse>(HttpStatusCode.Created);

        invoice.Number.Should().Be("2026/0042");
        invoice.Status.Should().Be(InvoiceStatus.Open);
        invoice.Outstanding.Should().Be(1210.50m);
        invoice.CustomerName.Should().Be("Alfa SL");

        var listed = await (await Client.GetAsync($"/api/invoices?status=Open&customerId={customer}")).ReadAsAsync<PagedResponse<InvoiceResponse>>();
        listed.Items.Should().ContainSingle().Which.Id.Should().Be(invoice.Id);
    }

    [IntegrationFact]
    public async Task Validates_invoices()
    {
        var customer = await SampleData.CreateCustomerAsync(Client, "Alfa SL", null);

        var invalid = await Client.PostJsonAsync("/api/invoices", new CreateInvoiceRequest("INV-1", customer, new DateOnly(2026, 10, 31), new DateOnly(2026, 10, 1), 10.555m));
        var unknownCustomer = await Client.PostJsonAsync("/api/invoices", new CreateInvoiceRequest("2026/0001", Guid.NewGuid(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 10m));

        (await invalid.ReadValidationProblemAsync()).Errors.Keys.Should().BeEquivalentTo("number", "amount", "dueDate");
        (await unknownCustomer.ReadValidationProblemAsync()).Errors.Keys.Should().BeEquivalentTo("customerId");
    }

    [IntegrationFact]
    public async Task Duplicate_invoice_numbers_conflict()
    {
        var customer = await SampleData.CreateCustomerAsync(Client, "Alfa SL", null);
        var request = new CreateInvoiceRequest("2026/0001", customer, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 10m);
        (await Client.PostJsonAsync("/api/invoices", request)).StatusCode.Should().Be(HttpStatusCode.Created);

        var duplicate = await Client.PostJsonAsync("/api/invoices", request with { Number = "2026/1" });

        var problem = await duplicate.ReadProblemAsync(HttpStatusCode.Conflict);
        problem.Detail.Should().Contain("2026/0001");
    }
}
