using System.Net;
using LedgerMatch.Api.Features.Customers;
using LedgerMatch.Api.Features.Invoices;

namespace LedgerMatch.IntegrationTests.Infrastructure;

/// <summary>The customers and invoices that the statements in <c>samples/</c> pay. Mirrors <c>samples/demo.sh</c>.</summary>
internal static class SampleData
{
    public static async Task<IReadOnlyDictionary<string, Guid>> SeedAsync(HttpClient client)
    {
        var pena = await CreateCustomerAsync(client, "Construcciones Peña S.L.", "ES91 2100 0418 4502 0005 1332");
        var garcia = await CreateCustomerAsync(client, "Talleres Hermanos García, S.A.", "ES60 0049 1500 0512 3456 7892");
        var levante = await CreateCustomerAsync(client, "Distribuciones Levante SL", null);
        var sonrisa = await CreateCustomerAsync(client, "Clínica Dental Sonrisa S.L.P.", "ES10 0182 2370 4202 0123 4567");
        var martinez = await CreateCustomerAsync(client, "Panadería Artesana Martínez", null);

        var invoices = new (string Number, Guid Customer, string Issued, string Due, decimal Amount)[]
        {
            ("2026/0040", pena, "2026-10-01", "2026-10-31", 1210.00m),
            ("2026/0041", pena, "2026-10-15", "2026-11-14", 605.00m),
            ("2026/0042", garcia, "2026-10-05", "2026-11-04", 2420.00m),
            ("2026/0043", garcia, "2026-10-20", "2026-11-19", 363.00m),
            ("2026/0044", garcia, "2026-10-25", "2026-11-24", 484.00m),
            ("2026/0045", levante, "2026-10-10", "2026-11-09", 726.00m),
            ("2026/0046", sonrisa, "2026-10-12", "2026-11-11", 1815.00m),
            ("2026/0047", martinez, "2026-10-18", "2026-11-17", 242.00m),
            ("2026/0048", sonrisa, "2026-11-01", "2026-12-01", 999.99m),
        };

        var ids = new Dictionary<string, Guid>();
        foreach (var (number, customer, issued, due, amount) in invoices)
        {
            var response = await client.PostJsonAsync(
                "/api/invoices",
                new CreateInvoiceRequest(number, customer, DateOnly.Parse(issued), DateOnly.Parse(due), amount));
            ids[number] = (await response.ReadAsAsync<InvoiceResponse>(HttpStatusCode.Created)).Id;
        }

        return ids;
    }

    public static async Task<Guid> CreateCustomerAsync(HttpClient client, string name, string? iban)
    {
        var response = await client.PostJsonAsync("/api/customers", new CustomerRequest(name, iban));
        return (await response.ReadAsAsync<CustomerResponse>(HttpStatusCode.Created)).Id;
    }

    public static byte[] Sample(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
}
